#!/usr/bin/env sh
set -eu
 
: "${APP_CONNSTRING:?APP_CONNSTRING is required}"
: "${ADMIN_CONNSTRING:?ADMIN_CONNSTRING is required}"
: "${TARGET_ENV:?TARGET_ENV is required}"
: "${VERSION:?VERSION is required (set from the package_version build arg)}"
: "${PACKAGE_NAME:?PACKAGE_NAME is required (set from the package_name build arg)}"
 
# Treats 1/true/yes/y (any case) as true, and everything else including empty as
# false. Mirrors AutomatedDeployment-AsBool in the NuGet step's script module.
is_true() {
  case "${1:-0}" in
    1|true|TRUE|True|yes|YES|Yes|y|Y) return 0 ;;
    *) return 1 ;;
  esac
}
 
# Base args. This set mirrors the NuGet step so both steps issue the same grate
# invocation for the same inputs.
set -- \
  --adminconnstring="$ADMIN_CONNSTRING" \
  --connstring="$APP_CONNSTRING" \
  --databasetype="${DATABASE_TYPE:-sqlserver}" \
  --sqlfilesdirectory=db \
  --version="$VERSION" \
  --environment="$TARGET_ENV" \
  --noninteractive \
  --donotstorescriptsruntext
 
# The package name arrives as a container repository name ("test-database-product") and grate
# wants it as the NuGet package id the same scripts ship under ("Test.Database.Product"),
# because --repo is recorded against every script it runs. Normalising here rather than
# relying on the build arg being spelled a particular way: split on any run of
# non-alphanumeric characters, title case each word, join with dots.
PACKAGE_NAME=$(printf '%s' "$PACKAGE_NAME" | awk '{
  n = split($0, parts, /[^A-Za-z0-9]+/)
  out = ""
  for (i = 1; i <= n; i++) {
    if (parts[i] == "") continue
    word = tolower(parts[i])
    titled = toupper(substr(word, 1, 1)) substr(word, 2)
    out = (out == "" ? titled : out "." titled)
  }
  print out
}')
 
if [ -z "$PACKAGE_NAME" ]; then
  echo "PACKAGE_NAME contained no letters or digits, so no repository name could be built" >&2
  exit 2
fi
 
# The NuGet package is named "<something>.Deployment"; a container repository normally is
# not, so the suffix is added when it is missing. After the normalisation above the casing is
# known, so an exact match is enough.
case "$PACKAGE_NAME" in
  *.Deployment) ;;
  *) PACKAGE_NAME="${PACKAGE_NAME}.Deployment" ;;
esac
 
# Per-package scripts-run schema, derived from the normalised name with the same rule the
# NuGet step's module uses (AutomatedDeployment-ToSchemaName): lower case, every run of
# non-alphanumeric characters becomes a single underscore, and a leading digit prefixed.
# Deriving it from the normalised name is what guarantees the two can never disagree, and
# means the _deployment ending comes along on its own rather than being appended separately.
# Underscores, not hyphens: grate does not quote the name in CREATE SCHEMA.
#
# Derived here rather than passed in because the Docker run step has no scripts: its
# environment variable mapping can only hold Octopus variable expressions, which cannot
# do this transformation. SCHEMA_NAME remains an override for the unusual case.
if [ -z "${SCHEMA_NAME:-}" ]; then
  SCHEMA_NAME=$(printf '%s' "$PACKAGE_NAME" \
    | tr '[:upper:]' '[:lower:]' \
    | sed -e 's/[^a-z0-9][^a-z0-9]*/_/g' -e 's/^_*//' -e 's/_*$//' -e 's/^[0-9]/s_&/')
fi
 
set -- "$@" --schema="$SCHEMA_NAME" --repo="$PACKAGE_NAME"
 
# Optional flags, added only when requested. TRANSACTION is the one that defaults on,
# matching the Transaction parameter on both step templates: a migration that fails
# part way through should roll back rather than leave the database half migrated. Note
# grate's own default is off, so this is a deliberate difference from bare grate.
if is_true "${ALLOW_ONETIME_CHANGES:-0}"; then set -- "$@" --warnandignoreononetimescriptchanges; fi
if is_true "${BASELINE:-0}";              then set -- "$@" --baseline; fi
if is_true "${DRYRUN:-0}";                then set -- "$@" --dryrun; fi
if is_true "${FORCEANYTIME:-0}";          then set -- "$@" --runallanytimescripts; fi
if is_true "${TRANSACTION:-1}";           then set -- "$@" --transaction; fi
 
# No WHATIF here. The Docker steps do not offer a What If parameter: a Docker run step has
# no scripts, so nothing on the Octopus side can decide to skip the work, and honouring it
# in the image only for this one service is a difference the process would have to know
# about. DRYRUN is the preview that does belong here, being grate's own --dryrun, which
# logs the scripts it would run against the real database and applies none of them.
 
# Deliberately does not log the assembled arguments: both connection strings contain
# credentials, and container stdout is not covered by Octopus sensitive-variable
# masking the way a script step's own output is.
echo "Running grate for $PACKAGE_NAME v$VERSION against $TARGET_ENV"
echo "Scripts-run schema: $SCHEMA_NAME"
 
# Replace shell with grate so Docker returns the real exit code
exec /app/grate "$@"
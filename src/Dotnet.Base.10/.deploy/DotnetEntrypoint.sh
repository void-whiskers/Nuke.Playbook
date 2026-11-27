#!/usr/bin/env sh
set -eu

# Entrypoint for a containerised .NET service. The base image sets ENTRYPOINT to this
# script, so the container's command arrives here as "$@" and is passed straight through
# to the service. That command is what the step template composes from
# DotNet_Default_ServiceArgs plus the step's own ServiceArgs.

# ENTRY_DLL can be specified when running the container,
# however a publish emits exactly one <assembly>.runtimeconfig.json, for the entry
# assembly, so the app image can skip the build arg entirely. Where ths is abigumous
# the script will fail and the user must specify ENTRY_DLL explicitly.
if [ -z "${ENTRY_DLL:-}" ]; then
  matches=0
  derived=""

  for config in /app/*.runtimeconfig.json; do
    if [ -f "$config" ]; then
      matches=$((matches + 1))
      derived="${config%.runtimeconfig.json}.dll"
    fi
  done

  if [ "$matches" -eq 1 ] && [ -f "$derived" ]; then
    ENTRY_DLL="${derived#/app/}"
    echo "ENTRY_DLL not set, using $ENTRY_DLL from the only runtimeconfig.json in /app"
  elif [ "$matches" -gt 1 ]; then
    echo "ENTRY_DLL is not set and /app holds $matches runtimeconfig.json files, so the entry assembly is ambiguous. Set ENTRY_DLL" >&2
    exit 2
  fi
fi

: "${ENTRY_DLL:?ENTRY_DLL env var not set (e.g. YourApp.dll), and no runtimeconfig.json in /app to derive it from}"

# Fails with the assemblies that are present rather than letting dotnet report a missing
# file with no clue as to what is actually there, which is the state a changed publish
# layout leaves the container in. /app is the bundled publish output, so the entry dll is
# one of the *.dll files in it; the filter only drops files that could not have been the
# entry dll anyway (json, pdbs, native libraries), which would otherwise bury the ones
# worth reading.
if [ ! -f "/app/$ENTRY_DLL" ]; then
  echo "ENTRY_DLL '/app/$ENTRY_DLL' does not exist. Assemblies in /app:" >&2

  found=0
  for dll in /app/*.dll; do
    # An unmatched glob stays literal, so test each candidate rather than trusting it.
    if [ -f "$dll" ]; then
      echo "  ${dll#/app/}" >&2
      found=1
    fi
  done

  if [ "$found" -eq 0 ]; then
    echo "  (none)" >&2
  fi

  exit 2
fi

# Startup context, so we have some logs for anyone wathching the container's output.
echo "Starting $ENTRY_DLL"
if [ -n "${ENV_CODE:-}" ]; then
  echo "Environment code: $ENV_CODE"
fi
if [ -n "${ASPNETCORE_ENVIRONMENT:-}" ]; then
  echo "DotNet environment: $ASPNETCORE_ENVIRONMENT"
fi
if [ -n "${DOTNET_ENVIRONMENT:-}" ]; then
  echo "DotNet environment: $DOTNET_ENVIRONMENT"
fi
if [ "$#" -gt 0 ]; then
  # Arguments are echoed, so secrets belong in environment variables, not here.
  echo "Arguments: $*"
fi

# exec, for two reasons. The service becomes PID 1, so the SIGTERM from "docker stop"
# reaches it and it gets to shut down cleanly rather than being killed when the stop
# timeout runs out. And the container's exit code becomes the service's own.
exec dotnet "/app/$ENTRY_DLL" "$@"

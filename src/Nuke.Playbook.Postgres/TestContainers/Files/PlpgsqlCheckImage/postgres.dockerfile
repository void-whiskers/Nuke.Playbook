# Layers plpgsql_check on top of the official postgres image. VerifyOwnedSchema uses it to
# statically check function/trigger bodies for dangling column/table references, which Postgres
# itself won't catch at CREATE FUNCTION time. Built on the fly per test run (see
# PostgresEngine.CreateTestServer) rather than pulled from a pre-built image, since supabase/postgres
# (the previous source for a preinstalled plpgsql_check) proved unreliable to pull/start.
ARG BASE_IMAGE=postgres:16
FROM ${BASE_IMAGE}

# PG_MAJOR is set by the upstream postgres image itself, so this tracks whatever major version
# BASE_IMAGE resolves to without needing to parse it out ourselves.
# Not pinned, for the same reason: the package follows the Postgres major of the base image.
# hadolint ignore=DL3008
RUN apt-get update \
 && apt-get install -y --no-install-recommends "postgresql-${PG_MAJOR}-plpgsql-check" \
 && rm -rf /var/lib/apt/lists/*

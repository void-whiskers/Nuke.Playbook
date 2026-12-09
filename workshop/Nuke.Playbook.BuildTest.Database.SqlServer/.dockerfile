# check=skip=InvalidDefaultArgInFrom
ARG base_image
FROM $base_image


# build args
ARG package_version
ENV VERSION=$package_version
ARG package_name
ENV PACKAGE_NAME=$package_name
ARG database_type
ENV DATABASE_TYPE=$database_type

# WORKDIR is /app, set by the base image; hadolint cannot see it.
# hadolint ignore=DL3045
COPY . ./db
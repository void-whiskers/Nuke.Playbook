# check=skip=InvalidDefaultArgInFrom
ARG base_image
FROM $base_image

# copy content. The build script works out where the application publishes to and runs
# docker build in that directory, so the context is the publish output and there is no
# path to spell here. WORKDIR is /app from the base image, so ./ is where it belongs.
# hadolint ignore=DL3045
COPY ./ ./

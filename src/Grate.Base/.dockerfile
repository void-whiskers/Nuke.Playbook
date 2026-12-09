FROM erikbra/grate:2.1.5
# apline based, apk upgrade
RUN apk upgrade --no-cache
 
WORKDIR /app
 
# USERNAME is an account name, not a secret
# hadolint ignore=DL3064
ARG USERNAME=gratedeploy
ARG USER_UID=1000
ARG USER_GID=$USER_UID

# Create the user, with explicit ids and USER set numerically below. Kubernetes cannot
# verify that a USER given as a name is non-root, so runAsNonRoot refuses to start a
# container whose image says "gratedeploy"; a number it can check.
RUN addgroup -g ${USER_GID} ${USERNAME} \
 && adduser -u ${USER_UID} -G ${USERNAME} -h /home/${USERNAME} -D ${USERNAME} \
 && chown ${USERNAME}:${USERNAME} /app

# USERNAME is an account name, not a secret
# hadolint ignore=DL3064
ENV USERNAME=$USERNAME
 
# config / runtime args
ENV APP_CONNSTRING="" \
    ADMIN_CONNSTRING="" \
    TARGET_ENV="" \
    DATABASE_TYPE="" \
    SCHEMA_NAME="" \
    ALLOW_ONETIME_CHANGES=0 \
    BASELINE=0 \
    FORCEANYTIME=0 \
    DRYRUN=0 \
    TRANSACTION=1
 

# copy deploy script
COPY --chown=${USERNAME}:${USERNAME} ./.deploy/GrateEntrypoint.sh /entrypoint.sh
RUN chmod +x /entrypoint.sh
USER $USER_UID
 
ENTRYPOINT ["/entrypoint.sh"]
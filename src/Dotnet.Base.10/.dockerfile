FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-amd64

# debian based, apt updates and cleaning
RUN export DEBIAN_FRONTEND=noninteractive && \
    apt-get update && \
    apt-get clean autoclean && \
    apt-get autoremove --yes && \
    rm -rf /var/lib/apt/lists/*

WORKDIR /app

# The .NET image ships a purpose-built non-root user for this: app, uid 1654, exposed as
# APP_UID. Preferred over Ubuntu 24.04's own ubuntu account, which is an interactive one
# with a login shell and membership of sudo, adm, dialout and friends. Nothing is created
# here, so the passwd package that creating a user needed is gone too.
# USERNAME is an account name, not a secret
# hadolint ignore=DL3064
ARG USERNAME=app
ARG USER_UID=1654
# USERNAME is an account name, not a secret
# hadolint ignore=DL3064
ENV USERNAME=$USERNAME

RUN chown $USERNAME:$USERNAME /app

# copy deploy script
COPY --chown=${USERNAME}:${USERNAME} ./.deploy/DotnetEntrypoint.sh /entrypoint.sh
RUN chmod +x /entrypoint.sh

# Numerically rather than USER $USERNAME. Kubernetes checks runAsNonRoot in the kubelet
# before the container starts and does not read the image's /etc/passwd, so a USER given as
# a name cannot be verified as non-root and the container is refused. A number it can check.
USER $USER_UID
# end of root permissions
#------------------------

ENTRYPOINT ["/entrypoint.sh"]

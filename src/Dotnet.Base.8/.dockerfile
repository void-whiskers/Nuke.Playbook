FROM mcr.microsoft.com/dotnet/aspnet:8.0-bookworm-slim-amd64
 
# debian based, apt updates and cleaning
RUN export DEBIAN_FRONTEND=noninteractive && \
    apt-get update && \
    apt-get install -y --no-install-recommends passwd && \
    apt-get clean autoclean && \
    apt-get autoremove --yes && \
    rm -rf /var/lib/apt/lists/* && \
    rm -rf /var/lib/{apt,dpkg,cache,log}/
 
WORKDIR /app
 
ARG USERNAME=dotnetapp
ARG USER_UID=1000
ARG USER_GID=$USER_UID
ENV USERNAME=$USERNAME
 
# Create the user
RUN groupadd --gid $USER_GID $USERNAME \
&& useradd --uid $USER_UID --gid $USER_GID -m $USERNAME \
&& chown $USERNAME:$USERNAME /app
 
# copy deploy script
COPY --chown=${USERNAME}:${USERNAME} ./.deploy/DotnetEntrypoint.sh /entrypoint.sh
RUN chmod +x /entrypoint.sh
 
USER $USER_UID
# end of root permissions
#------------------------
 
ENTRYPOINT ["/entrypoint.sh"]
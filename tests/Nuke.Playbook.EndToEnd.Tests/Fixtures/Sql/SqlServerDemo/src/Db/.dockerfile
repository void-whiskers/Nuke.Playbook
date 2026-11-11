FROM erikbra/grate:2.1.5

WORKDIR /app

ARG package_version
ENV VERSION=$package_version

COPY . ./db

ENTRYPOINT ["/bin/sh", "-c", "exec /app/grate --connstring=\"$APP_CONNSTRING\" --adminconnstring=\"$ADMIN_CONNSTRING\" --databasetype=\"$DATABASE_TYPE\" --sqlfilesdirectory=db --version=\"$VERSION\" --environment=\"$TARGET_ENV\" --noninteractive --transaction"]

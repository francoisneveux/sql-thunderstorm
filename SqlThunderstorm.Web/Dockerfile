# See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS base
RUN apk add --no-cache icu-libs openssl tzdata
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
# /app/data holds the editable configuration (sqlthunderstorm.config.json) and must be a volume
# so it survives redeployments; DataProtection-Keys must persist too or stored passwords become unreadable.
RUN mkdir -p /home/app/.aspnet/DataProtection-Keys /app/data && chown -R $APP_UID /home/app/.aspnet /app/data
USER $APP_UID
WORKDIR /app
EXPOSE 8080


# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
ARG BUILD_CONFIGURATION=Release
# Version computed by the CI (1.2.5 or 1.2.5-feature-login.42); empty = VersionPrefix of Directory.Build.props
ARG VERSION=
WORKDIR /src
COPY ["SqlThunderstorm.Web/SqlThunderstorm.Web.csproj", "SqlThunderstorm.Web/"]
COPY ["SqlThunderstorm.Domain/SqlThunderstorm.Domain.csproj", "SqlThunderstorm.Domain/"]
COPY ["SqlThunderstorm.Infrastructure.SQLServer/SqlThunderstorm.Infrastructure.SQLServer.csproj", "SqlThunderstorm.Infrastructure.SQLServer/"]
COPY ["SqlThunderstorm.Infrastructure.ClickHouse/SqlThunderstorm.Infrastructure.ClickHouse.csproj", "SqlThunderstorm.Infrastructure.ClickHouse/"]
COPY ["SqlThunderstorm.Infrastructure.PostgreSql/SqlThunderstorm.Infrastructure.PostgreSql.csproj", "SqlThunderstorm.Infrastructure.PostgreSql/"]
COPY ["SqlThunderstorm.Infrastructure.MySql/SqlThunderstorm.Infrastructure.MySql.csproj", "SqlThunderstorm.Infrastructure.MySql/"]
COPY ["SqlThunderstorm.Infrastructure.Oracle/SqlThunderstorm.Infrastructure.Oracle.csproj", "SqlThunderstorm.Infrastructure.Oracle/"]
RUN dotnet restore "./SqlThunderstorm.Web/SqlThunderstorm.Web.csproj"
COPY . .
WORKDIR "/src/SqlThunderstorm.Web"
RUN dotnet build "./SqlThunderstorm.Web.csproj" -c $BUILD_CONFIGURATION ${VERSION:+-p:Version="$VERSION"} -o /app/build

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
ARG VERSION=
RUN dotnet publish "./SqlThunderstorm.Web.csproj" -c $BUILD_CONFIGURATION ${VERSION:+-p:Version="$VERSION"} -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
COPY --chmod=755 docker/entrypoint.sh /app/entrypoint.sh
ENTRYPOINT ["/app/entrypoint.sh"]
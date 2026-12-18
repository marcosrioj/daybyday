FROM node:24.15.0-bookworm-slim@sha256:4e6b70dd6cbfc88c8157ba19aa3d9f9cce6ba4703576d55459e45efcbc9c5f5d AS web
WORKDIR /src
COPY apps/web/package*.json ./
RUN npm ci --include=dev --strict-peer-deps --no-audit --no-fund
COPY apps/web/ ./
ENV NODE_ENV=production
RUN npm run build -- --mode production

FROM mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:2a660309f71c98a08ed4f643fa97af262918c1ceb692121c05b08ad9b5e36e01 AS build
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1
WORKDIR /src
COPY global.json Directory.* ./
COPY dotnet/ dotnet/
RUN dotnet restore dotnet/DayByDay.Api.Host --locked-mode -p:Configuration=Release \
    && dotnet publish dotnet/DayByDay.Api.Host -c Release --no-restore -o /out \
       -p:DebugType=None -p:DebugSymbols=false -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0.1@sha256:5cc5fe85eb117efd296c76547c44d24ff2aea1e90000a881f0a1c15748efda60
# Apply the distribution's account-file fixes and omit unused base-image tooling.
RUN apt-get -o APT::Update::Error-Mode=any update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends --only-upgrade login.defs passwd \
    && rm -rf /var/lib/apt/lists/* /usr/bin/pebble
WORKDIR /app
ENV DOTNET_ENVIRONMENT=Production ASPNETCORE_ENVIRONMENT=Production
COPY --from=build /out/ ./
COPY --from=web /src/dist/ wwwroot/
USER $APP_UID
ENTRYPOINT ["dotnet","DayByDay.Api.Host.dll"]

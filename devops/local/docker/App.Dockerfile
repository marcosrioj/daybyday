FROM node:24.15.0-bookworm-slim@sha256:4e6b70dd6cbfc88c8157ba19aa3d9f9cce6ba4703576d55459e45efcbc9c5f5d AS portal
WORKDIR /src
COPY apps/portal/package*.json ./
RUN npm ci --no-audit --no-fund
COPY apps/portal/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:2a660309f71c98a08ed4f643fa97af262918c1ceb692121c05b08ad9b5e36e01 AS build
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1
WORKDIR /src
COPY global.json Directory.* ./
COPY dotnet/ dotnet/
RUN dotnet restore dotnet/DayByDay.Host --locked-mode \
    && dotnet publish dotnet/DayByDay.Host -c Release --no-restore -o /out

FROM mcr.microsoft.com/dotnet/aspnet:11.0.1@sha256:5cc5fe85eb117efd296c76547c44d24ff2aea1e90000a881f0a1c15748efda60
WORKDIR /app
COPY --from=build /out/ ./
COPY --from=portal /src/dist/ wwwroot/
USER $APP_UID
ENTRYPOINT ["dotnet","DayByDay.Host.dll"]

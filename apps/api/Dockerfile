# Build context: apps/api
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props Scentia.slnx ./
COPY src/Scentia.Api/Scentia.Api.csproj src/Scentia.Api/
COPY src/Scentia.Identity/Scentia.Identity.csproj src/Scentia.Identity/
COPY src/Scentia.Catalog/Scentia.Catalog.csproj src/Scentia.Catalog/
COPY src/Scentia.Library/Scentia.Library.csproj src/Scentia.Library/
COPY src/Scentia.Billing/Scentia.Billing.csproj src/Scentia.Billing/
COPY src/Scentia.Referrals/Scentia.Referrals.csproj src/Scentia.Referrals/
COPY src/Scentia.Community/Scentia.Community.csproj src/Scentia.Community/
COPY src/Scentia.Admin/Scentia.Admin.csproj src/Scentia.Admin/
COPY src/Scentia.Contracts/Scentia.Contracts.csproj src/Scentia.Contracts/
COPY tests/Scentia.Api.Tests/Scentia.Api.Tests.csproj tests/Scentia.Api.Tests/
RUN dotnet restore
COPY src/ src/
RUN dotnet publish src/Scentia.Api/Scentia.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS runtime
WORKDIR /app
# Pull in OS security fixes released after the base image was built.
RUN apk upgrade --no-cache
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
# Folder for approved catalog photos (Catalog:Photos:Directory); a named volume mounted here inherits this owner.
RUN mkdir -p /data/catalog-photos && chown $APP_UID:0 /data/catalog-photos
ENV Catalog__Photos__Directory=/data/catalog-photos
# Alpine image (musl, small); never run as root. APP_UID is the base image unprivileged user.
USER $APP_UID
ENTRYPOINT ["dotnet", "Scentia.Api.dll"]

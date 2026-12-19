FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Project files first so the restore layer is cached until dependencies change.
COPY Directory.Build.props global.json .editorconfig RateLimiter.slnx ./
COPY src/RateLimiter.Core/RateLimiter.Core.csproj src/RateLimiter.Core/
COPY src/RateLimiter.Infrastructure/RateLimiter.Infrastructure.csproj src/RateLimiter.Infrastructure/
COPY src/RateLimiter.Web/RateLimiter.Web.csproj src/RateLimiter.Web/
COPY tests/RateLimiter.Core.Tests/RateLimiter.Core.Tests.csproj tests/RateLimiter.Core.Tests/
COPY tests/RateLimiter.Web.Tests/RateLimiter.Web.Tests.csproj tests/RateLimiter.Web.Tests/
COPY tests/RateLimiter.Integration.Tests/RateLimiter.Integration.Tests.csproj tests/RateLimiter.Integration.Tests/
RUN dotnet restore RateLimiter.slnx

COPY src/ src/
COPY tests/ tests/
RUN dotnet build RateLimiter.slnx -c Release --no-restore

FROM build AS test
ENTRYPOINT ["dotnet", "test", "--solution", "RateLimiter.slnx", "-c", "Release", "--no-build"]

FROM build AS publish
RUN dotnet publish src/RateLimiter.Web/RateLimiter.Web.csproj -c Release --no-build -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=publish /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "RateLimiter.Web.dll"]

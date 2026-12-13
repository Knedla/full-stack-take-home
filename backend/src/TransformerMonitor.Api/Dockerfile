# The Api image. Build context: backend/ (see docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore from the project files alone, so that a change in the code does not download the packages again.
COPY src/TransformerMonitor.Data/TransformerMonitor.Data.csproj src/TransformerMonitor.Data/
COPY src/TransformerMonitor.Api/TransformerMonitor.Api.csproj src/TransformerMonitor.Api/
RUN dotnet restore src/TransformerMonitor.Api

COPY src/TransformerMonitor.Data/ src/TransformerMonitor.Data/
COPY src/TransformerMonitor.Api/ src/TransformerMonitor.Api/
RUN dotnet publish src/TransformerMonitor.Api --no-restore -c Release -o /app -p:UseAppHost=false

# The ASP.NET Core runtime; it listens on port 8080 (ASPNETCORE_HTTP_PORTS in the image).
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# The non-root user the .NET images provide.
USER $APP_UID
ENTRYPOINT ["dotnet", "TransformerMonitor.Api.dll"]

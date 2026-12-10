# The Migrator image. Build context: backend/ (see docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore from the project files alone, so that a change in the code does not download the packages again.
COPY src/TransformerMonitor.Data/TransformerMonitor.Data.csproj src/TransformerMonitor.Data/
COPY src/TransformerMonitor.Migrator/TransformerMonitor.Migrator.csproj src/TransformerMonitor.Migrator/
RUN dotnet restore src/TransformerMonitor.Migrator

COPY src/TransformerMonitor.Data/ src/TransformerMonitor.Data/
COPY src/TransformerMonitor.Migrator/ src/TransformerMonitor.Migrator/
RUN dotnet publish src/TransformerMonitor.Migrator --no-restore -c Release -o /app -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
# The non-root user the .NET images provide.
USER $APP_UID
ENTRYPOINT ["dotnet", "TransformerMonitor.Migrator.dll"]

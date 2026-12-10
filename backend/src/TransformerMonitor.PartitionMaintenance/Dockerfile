# The PartitionMaintenance image. Build context: backend/ (see docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore from the project files alone, so that a change in the code does not download the packages again.
COPY src/TransformerMonitor.Data/TransformerMonitor.Data.csproj src/TransformerMonitor.Data/
COPY src/TransformerMonitor.PartitionMaintenance/TransformerMonitor.PartitionMaintenance.csproj src/TransformerMonitor.PartitionMaintenance/
RUN dotnet restore src/TransformerMonitor.PartitionMaintenance

COPY src/TransformerMonitor.Data/ src/TransformerMonitor.Data/
COPY src/TransformerMonitor.PartitionMaintenance/ src/TransformerMonitor.PartitionMaintenance/
RUN dotnet publish src/TransformerMonitor.PartitionMaintenance --no-restore -c Release -o /app -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
# The non-root user the .NET images provide.
USER $APP_UID
ENTRYPOINT ["dotnet", "TransformerMonitor.PartitionMaintenance.dll"]

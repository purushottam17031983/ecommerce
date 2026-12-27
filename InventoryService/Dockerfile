# syntax=docker/dockerfile:1
# Image for Inventory.Api. Build it from the repository root:
#   docker build -f InventoryService/Dockerfile -t inventory-service .

# --- Build: has the .NET SDK, is not part of the final image ---
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Project files first, so "restore" is only repeated when a package or reference changes.
COPY InventoryService/Inventory.Domain/Inventory.Domain.csproj InventoryService/Inventory.Domain/
COPY InventoryService/Inventory.Application/Inventory.Application.csproj InventoryService/Inventory.Application/
COPY InventoryService/Inventory.Infrastructure/Inventory.Infrastructure.csproj InventoryService/Inventory.Infrastructure/
COPY InventoryService/Inventory.Api/Inventory.Api.csproj InventoryService/Inventory.Api/
RUN dotnet restore InventoryService/Inventory.Api/Inventory.Api.csproj

COPY InventoryService/ InventoryService/
RUN dotnet publish InventoryService/Inventory.Api/Inventory.Api.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false

# --- Runtime: only ASP.NET Core and the published files ---
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# The SQLite file lives in /data, the only folder the non-root user may write to.
RUN mkdir /data && chown $APP_UID /data
ENV ConnectionStrings__InventoryDb="Data Source=/data/inventory.db"

COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Inventory.Api.dll"]

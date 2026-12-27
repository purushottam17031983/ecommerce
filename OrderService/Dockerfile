# syntax=docker/dockerfile:1
# Image for Order.Api. Build it from the repository root:
#   docker build -f OrderService/Dockerfile -t order-service .

# --- Build: has the .NET SDK, is not part of the final image ---
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Project files first, so "restore" is only repeated when a package or reference changes.
COPY OrderService/Order.Domain/Order.Domain.csproj OrderService/Order.Domain/
COPY OrderService/Order.Application/Order.Application.csproj OrderService/Order.Application/
COPY OrderService/Order.Infrastructure/Order.Infrastructure.csproj OrderService/Order.Infrastructure/
COPY OrderService/Order.Api/Order.Api.csproj OrderService/Order.Api/
RUN dotnet restore OrderService/Order.Api/Order.Api.csproj

COPY OrderService/ OrderService/
RUN dotnet publish OrderService/Order.Api/Order.Api.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false

# --- Runtime: only ASP.NET Core and the published files ---
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# The SQLite file lives in /data, the only folder the non-root user may write to.
RUN mkdir /data && chown $APP_UID /data
ENV ConnectionStrings__OrdersDb="Data Source=/data/orders.db"

COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Order.Api.dll"]

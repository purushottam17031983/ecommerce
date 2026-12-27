# syntax=docker/dockerfile:1
# Image for Payment.Api. Build it from the repository root:
#   docker build -f PaymentService/Dockerfile -t payment-service .

# --- Build: has the .NET SDK, is not part of the final image ---
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Project files first, so "restore" is only repeated when a package or reference changes.
COPY PaymentService/Payment.Domain/Payment.Domain.csproj PaymentService/Payment.Domain/
COPY PaymentService/Payment.Application/Payment.Application.csproj PaymentService/Payment.Application/
COPY PaymentService/Payment.Infrastructure/Payment.Infrastructure.csproj PaymentService/Payment.Infrastructure/
COPY PaymentService/Payment.Api/Payment.Api.csproj PaymentService/Payment.Api/
RUN dotnet restore PaymentService/Payment.Api/Payment.Api.csproj

COPY PaymentService/ PaymentService/
RUN dotnet publish PaymentService/Payment.Api/Payment.Api.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false

# --- Runtime: only ASP.NET Core and the published files ---
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# The SQLite file lives in /data, the only folder the non-root user may write to.
RUN mkdir /data && chown $APP_UID /data
ENV ConnectionStrings__PaymentsDb="Data Source=/data/payments.db"

COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Payment.Api.dll"]

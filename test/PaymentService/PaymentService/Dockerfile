# Build
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY test/PaymentService/PaymentService/PaymentService.csproj test/PaymentService/PaymentService/
RUN dotnet restore test/PaymentService/PaymentService/PaymentService.csproj

COPY test/PaymentService/PaymentService/ test/PaymentService/PaymentService
WORKDIR /src/test/PaymentService/PaymentService
RUN dotnet publish PaymentService.csproj -c Release -o /app/publish --no-restore

# Runtime
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:5002
EXPOSE 5002
ENTRYPOINT ["dotnet", "PaymentService.dll"]

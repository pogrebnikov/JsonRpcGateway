# Build
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY test/OrderService/OrderService/OrderService.csproj test/OrderService/OrderService/
RUN dotnet restore test/OrderService/OrderService/OrderService.csproj

COPY test/OrderService/OrderService/ test/OrderService/OrderService/
WORKDIR /src/test/OrderService/OrderService
RUN dotnet publish OrderService.csproj -c Release -o /app/publish --no-restore

# Runtime
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:5001
EXPOSE 5001
ENTRYPOINT ["dotnet", "OrderService.dll"]

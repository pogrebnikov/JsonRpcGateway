# Build
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY src/JsonRpcGateway/JsonRpcGateway.csproj src/JsonRpcGateway/
RUN dotnet restore src/JsonRpcGateway/JsonRpcGateway.csproj

COPY src/JsonRpcGateway/ src/JsonRpcGateway/
WORKDIR /src/src/JsonRpcGateway
RUN dotnet publish JsonRpcGateway.csproj -c Release -o /app/publish --no-restore

# Runtime
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:5000
EXPOSE 5000
ENTRYPOINT ["dotnet", "JsonRpcGateway.dll"]

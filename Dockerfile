FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY backend/ProductStorageAPI/ProductStorageAPI/ProductStorageAPI.csproj ./
RUN dotnet restore ProductStorageAPI.csproj
COPY backend/ProductStorageAPI/ProductStorageAPI/ ./
RUN dotnet publish ProductStorageAPI.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS runtime
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    Database__Provider=PostgreSQL \
    DOTNET_gcServer=0 \
    DOTNET_GCHeapHardLimitPercent=60 \
    DOTNET_EnableDiagnostics=0
COPY --from=build /app/publish ./
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "ProductStorageAPI.dll"]

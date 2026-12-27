FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilacao
WORKDIR /origem

COPY codigo-fonte/Gateway.API/Gateway.API.csproj codigo-fonte/Gateway.API/
RUN dotnet restore codigo-fonte/Gateway.API/Gateway.API.csproj

COPY codigo-fonte/Gateway.API/ codigo-fonte/Gateway.API/
RUN dotnet publish codigo-fonte/Gateway.API/Gateway.API.csproj \
    --configuration Release \
    --no-restore \
    --output /publicacao \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS execucao
WORKDIR /aplicacao
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

RUN apt-get update \
    && apt-get install --no-install-recommends --yes curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=compilacao /publicacao .
USER $APP_UID

HEALTHCHECK --interval=30s --timeout=3s --start-period=10s --retries=3 \
    CMD curl --fail --silent http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "Gateway.API.dll"]

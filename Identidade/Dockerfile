FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilacao
WORKDIR /origem

COPY codigo-fonte/Identidade.Dominio/Identidade.Dominio.csproj codigo-fonte/Identidade.Dominio/
COPY codigo-fonte/Identidade.Aplicacao/Identidade.Aplicacao.csproj codigo-fonte/Identidade.Aplicacao/
COPY codigo-fonte/Identidade.Infraestrutura/Identidade.Infraestrutura.csproj codigo-fonte/Identidade.Infraestrutura/
COPY codigo-fonte/Identidade.API/Identidade.API.csproj codigo-fonte/Identidade.API/
RUN dotnet restore codigo-fonte/Identidade.API/Identidade.API.csproj

COPY codigo-fonte/ codigo-fonte/
RUN dotnet publish codigo-fonte/Identidade.API/Identidade.API.csproj \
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

HEALTHCHECK --interval=30s --timeout=3s --start-period=20s --retries=3 \
    CMD curl --fail --silent http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "Identidade.API.dll"]

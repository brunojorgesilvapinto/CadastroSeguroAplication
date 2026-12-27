FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilacao
WORKDIR /origem

COPY codigo-fonte/Usuarios.Dominio/Usuarios.Dominio.csproj codigo-fonte/Usuarios.Dominio/
COPY codigo-fonte/Usuarios.Aplicacao/Usuarios.Aplicacao.csproj codigo-fonte/Usuarios.Aplicacao/
COPY codigo-fonte/Usuarios.Infraestrutura/Usuarios.Infraestrutura.csproj codigo-fonte/Usuarios.Infraestrutura/
COPY codigo-fonte/Usuarios.API/Usuarios.API.csproj codigo-fonte/Usuarios.API/
RUN dotnet restore codigo-fonte/Usuarios.API/Usuarios.API.csproj

COPY codigo-fonte/ codigo-fonte/
RUN dotnet publish codigo-fonte/Usuarios.API/Usuarios.API.csproj \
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

ENTRYPOINT ["dotnet", "Usuarios.API.dll"]

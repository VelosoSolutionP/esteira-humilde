FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ProibidoEntrada.slnx ./
COPY src/ src/
RUN dotnet publish src/ProibidoEntrada.Api -c Release -o /app --nologo

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# correção da Esteira QA: pacotes do sistema com versão corrigida
RUN apt-get update && apt-get upgrade -y --no-install-recommends && rm -rf /var/lib/apt/lists/*
# git: a verificação lista só os arquivos versionados (respeita o .gitignore).
RUN apt-get update && apt-get install -y --no-install-recommends git && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "ProibidoEntrada.Api.dll"]

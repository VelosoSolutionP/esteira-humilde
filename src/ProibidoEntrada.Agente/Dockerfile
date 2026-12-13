FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ProibidoEntrada.Domain/ src/ProibidoEntrada.Domain/
COPY src/ProibidoEntrada.Contratos/ src/ProibidoEntrada.Contratos/
COPY src/ProibidoEntrada.Varredura/ src/ProibidoEntrada.Varredura/
COPY src/ProibidoEntrada.Agente/ src/ProibidoEntrada.Agente/
RUN dotnet publish src/ProibidoEntrada.Agente -c Release -o /app --nologo

FROM mcr.microsoft.com/dotnet/runtime:10.0
# correção da Esteira QA: pacotes do sistema com versão corrigida
RUN apt-get update && apt-get upgrade -y --no-install-recommends && rm -rf /var/lib/apt/lists/*
# git: lê só o que está versionado no repositório (respeita o .gitignore).
RUN apt-get update && apt-get install -y --no-install-recommends git ca-certificates && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /dados && chown "$APP_UID" /dados && chmod 700 /dados
WORKDIR /app
COPY --from=build /app .
LABEL br.com.velososolution.proibido-entrada.papel="agente"
# Sem root: o agente só lê.
USER $APP_UID
ENV DOTNET_hostBuilder__reloadConfigOnChange=false
ENTRYPOINT ["dotnet", "proibido-entrada-agente.dll"]

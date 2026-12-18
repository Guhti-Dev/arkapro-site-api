# ── Etapa 1: build ────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore em camada própria (só refaz quando um .csproj muda)
COPY global.json ArkaPro.Site.slnx ./
COPY ArkaPro.Site.Domain/ArkaPro.Site.Domain.csproj ArkaPro.Site.Domain/
COPY ArkaPro.Site.Application/ArkaPro.Site.Application.csproj ArkaPro.Site.Application/
COPY ArkaPro.Site.Infrastructure/ArkaPro.Site.Infrastructure.csproj ArkaPro.Site.Infrastructure/
COPY ArkaPro.Site.Api/ArkaPro.Site.Api.csproj ArkaPro.Site.Api/
RUN dotnet restore ArkaPro.Site.Api/ArkaPro.Site.Api.csproj

COPY . .
RUN dotnet publish ArkaPro.Site.Api/ArkaPro.Site.Api.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ── Etapa 2: runtime ──────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
# A imagem oficial já escuta na 8080 (ASPNETCORE_HTTP_PORTS)
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

COPY --from=build /app/publish .

# Usuário sem privilégios (já existe na imagem oficial)
USER $APP_UID

ENTRYPOINT ["dotnet", "ArkaPro.Site.Api.dll"]

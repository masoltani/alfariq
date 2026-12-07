# Image de l'API (US-020). Contexte de build : la racine du dépôt.
#   docker build -f src/AlFariq.Api/Dockerfile -t alfariq-api .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/AlFariq.Domain/ src/AlFariq.Domain/
COPY src/AlFariq.Infrastructure/ src/AlFariq.Infrastructure/
COPY src/AlFariq.Api/ src/AlFariq.Api/
RUN dotnet publish src/AlFariq.Api/AlFariq.Api.csproj -c Release -o /app --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_gcServer=0
USER $APP_UID
# Render fournit PORT ; sans lui, l'API écoute sur 8080.
ENV PORT=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "AlFariq.Api.dll"]

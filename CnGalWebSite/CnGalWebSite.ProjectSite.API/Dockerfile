#See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS base
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["CnGalWebSite/Directory.Build.props", "CnGalWebSite/Directory.Packages.props", "CnGalWebSite/"]
COPY ["CnGalWebSite/CnGalWebSite.ProjectSite.API/CnGalWebSite.ProjectSite.API.csproj", "CnGalWebSite/CnGalWebSite.ProjectSite.API/"]
COPY ["CnGalWebSite/CnGalWebSite.Core/CnGalWebSite.Core.csproj", "CnGalWebSite/CnGalWebSite.Core/"]
COPY ["CnGalWebSite/CnGalWebSite.DataModel/CnGalWebSite.DataModel.csproj", "CnGalWebSite/CnGalWebSite.DataModel/"]
COPY ["CnGalWebSite/CnGalWebSite.EventBus/CnGalWebSite.EventBus.csproj", "CnGalWebSite/CnGalWebSite.EventBus/"]
COPY ["CnGalWebSite/CnGalWebSite.Extensions/CnGalWebSite.Extensions.csproj", "CnGalWebSite/CnGalWebSite.Extensions/"]
COPY ["CnGalWebSite/CnGalWebSite.HealthCheck/CnGalWebSite.HealthCheck.csproj", "CnGalWebSite/CnGalWebSite.HealthCheck/"]
COPY ["CnGalWebSite/CnGalWebSite.ProjectSite.Models/CnGalWebSite.ProjectSite.Models.csproj", "CnGalWebSite/CnGalWebSite.ProjectSite.Models/"]
RUN dotnet restore "CnGalWebSite/CnGalWebSite.ProjectSite.API/CnGalWebSite.ProjectSite.API.csproj"
COPY . .
WORKDIR "/src/CnGalWebSite/CnGalWebSite.ProjectSite.API"

FROM build AS publish
RUN dotnet publish "CnGalWebSite.ProjectSite.API.csproj" -c $BUILD_CONFIGURATION --no-restore -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "CnGalWebSite.ProjectSite.API.dll"]

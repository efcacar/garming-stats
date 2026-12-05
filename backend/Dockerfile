FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/GarminStats.Api/GarminStats.Api.csproj src/GarminStats.Api/
RUN dotnet restore src/GarminStats.Api/GarminStats.Api.csproj
COPY src/ src/
RUN dotnet publish src/GarminStats.Api/GarminStats.Api.csproj -c Release -o /out --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_URLS=http://+:8080 ASPNETCORE_ENVIRONMENT=Production DOTNET_EnableDiagnostics=0
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "GarminStats.Api.dll"]

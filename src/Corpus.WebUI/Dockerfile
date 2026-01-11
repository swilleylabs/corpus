FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["src/Corpus.WebUI/Corpus.WebUI.csproj", "src/Corpus.WebUI/"]
RUN dotnet restore "src/Corpus.WebUI/Corpus.WebUI.csproj"
COPY . .
WORKDIR "/src/src/Corpus.WebUI"
RUN dotnet build "./Corpus.WebUI.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./Corpus.WebUI.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Corpus.WebUI.dll"]

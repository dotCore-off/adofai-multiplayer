# À construire depuis la racine du dépôt : docker build -f src/Server/Dockerfile -t tournoidelom .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY Directory.Build.props ./
COPY src/Protocol src/Protocol
COPY src/Server src/Server
RUN dotnet publish src/Server -c Release -o /app

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
USER app
EXPOSE 27500
ENTRYPOINT ["dotnet", "TournoiDelom.Server.dll"]

# 1) Build the Angular app
FROM node:22-alpine AS client
WORKDIR /client
COPY client/package.json client/package-lock.json ./
RUN npm ci
COPY client/ ./
RUN npx ng build

# 2) Build the .NET API
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS server
WORKDIR /src
COPY server/Helpdesk.Api/Helpdesk.Api.csproj server/Helpdesk.Api/
RUN dotnet restore server/Helpdesk.Api/Helpdesk.Api.csproj
COPY server/Helpdesk.Api/ server/Helpdesk.Api/
RUN dotnet publish server/Helpdesk.Api -c Release -o /app --no-restore

# 3) One small runtime image: the API serves the Angular files from wwwroot
FROM mcr.microsoft.com/dotnet/aspnet:11.0
# Links the image on ghcr.io to this repository (and its public visibility).
LABEL org.opencontainers.image.source="https://github.com/WarunaSLFI/it-helpdesk"
LABEL org.opencontainers.image.description="IT Helpdesk: ASP.NET Core API serving the Angular app"
WORKDIR /app
COPY --from=server /app ./
COPY --from=client /client/dist/client/browser ./wwwroot
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Helpdesk.Api.dll"]

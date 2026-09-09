# Build the browser application; no credentials belong in this stage.
FROM node:24-bookworm-slim AS frontend
WORKDIR /src/frontend
COPY src/frontend/package.json src/frontend/package-lock.json ./
RUN npm ci
COPY src/frontend/ ./
RUN npm run build

# Publish the .NET application separately so the runtime image contains no SDK.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src
COPY src/backend/ ./backend/
RUN dotnet restore backend/Mira.API/Mira.API.csproj
RUN dotnet publish backend/Mira.API/Mira.API.csproj -c Release --no-restore -o /publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=backend /publish ./
COPY --from=frontend /src/frontend/dist/mira-web/browser/ ./wwwroot/
ENV ASPNETCORE_HTTP_PORTS=10000
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 10000
USER $APP_UID
ENTRYPOINT ["dotnet", "Mira.API.dll"]

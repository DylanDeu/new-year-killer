FROM node:22-alpine AS frontend-build
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend-build
WORKDIR /src
COPY backend/Killer.Api/Killer.Api.csproj backend/Killer.Api/
RUN dotnet restore backend/Killer.Api/Killer.Api.csproj
COPY backend/Killer.Api/ backend/Killer.Api/
RUN dotnet publish backend/Killer.Api/Killer.Api.csproj --configuration Release --output /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=backend-build /app/publish ./
COPY --from=frontend-build /src/frontend/dist ./wwwroot
RUN mkdir -p /var/data
ENV ASPNETCORE_HTTP_PORTS=10000
ENV KILLER_DB_PATH=/var/data/killer.db
EXPOSE 10000
ENTRYPOINT ["dotnet", "Killer.Api.dll"]

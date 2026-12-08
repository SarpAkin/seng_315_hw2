# syntax=docker/dockerfile:1

FROM node:22-alpine AS frontend-build
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
ARG VITE_SOAP_BASE_URL=/
ENV VITE_SOAP_BASE_URL=$VITE_SOAP_BASE_URL
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend-build
WORKDIR /src
COPY global.json ./
COPY BankConnect.Abstractions/*.csproj BankConnect.Abstractions/
COPY BankConnect.Data/*.csproj BankConnect.Data/
COPY BankConnect.Api/*.csproj BankConnect.Api/
COPY BankConnect.Seeder/*.csproj BankConnect.Seeder/
RUN dotnet restore BankConnect.Api/BankConnect.Api.csproj
RUN dotnet restore BankConnect.Seeder/BankConnect.Seeder.csproj
COPY BankConnect.Abstractions/ BankConnect.Abstractions/
COPY BankConnect.Data/ BankConnect.Data/
COPY BankConnect.Api/ BankConnect.Api/
COPY BankConnect.Seeder/ BankConnect.Seeder/
RUN dotnet publish BankConnect.Api/BankConnect.Api.csproj -c Release -o /out/api --no-restore
RUN dotnet publish BankConnect.Seeder/BankConnect.Seeder.csproj -c Release -o /out/seeder --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
WORKDIR /app
EXPOSE 5080
ENV ASPNETCORE_URLS=http://+:5080

FROM base AS seeder
COPY --from=backend-build /out/seeder ./
USER $APP_UID
ENTRYPOINT ["dotnet", "BankConnect.Seeder.dll"]

FROM base AS runtime
COPY --from=backend-build /out/api ./
COPY --from=frontend-build /src/frontend/dist ./wwwroot
USER $APP_UID
ENTRYPOINT ["dotnet", "BankConnect.Api.dll"]

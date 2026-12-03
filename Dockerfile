# syntax=docker/dockerfile:1

# ---- Build stage: restore and publish the API
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Copy only the project files first, so the (slow) restore step is cached until a project file changes
COPY Directory.Build.props ./
COPY src/KohiLink.Domain/KohiLink.Domain.csproj src/KohiLink.Domain/
COPY src/KohiLink.Application/KohiLink.Application.csproj src/KohiLink.Application/
COPY src/KohiLink.Infrastructure/KohiLink.Infrastructure.csproj src/KohiLink.Infrastructure/
COPY src/KohiLink.Api/KohiLink.Api.csproj src/KohiLink.Api/
RUN dotnet restore src/KohiLink.Api/KohiLink.Api.csproj

COPY src/ src/
RUN dotnet publish src/KohiLink.Api/KohiLink.Api.csproj -c Release -o /app/publish --no-restore

# ---- Runtime stage: a small image with only what is needed to run
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
RUN mkdir -p /home/app/.aspnet/DataProtection-Keys \
    && chown -R $APP_UID /home/app/.aspnet
COPY --from=build /app/publish .

# The PORT variable (set by the host) overrides this default; see Program.cs
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

# Do not run as root
USER $APP_UID
ENTRYPOINT ["dotnet", "KohiLink.Api.dll"]

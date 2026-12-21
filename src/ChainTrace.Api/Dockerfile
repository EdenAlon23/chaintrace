# syntax=docker/dockerfile:1
# Build context: repository root (needs Directory.Build.props and all src projects).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/ ./src/
RUN dotnet publish src/ChainTrace.Api/ChainTrace.Api.csproj -c Release -o /app -p:RestoreLockedMode=true

# Chiseled image: no shell, no package manager, non-root by default. Far smaller attack surface.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
WORKDIR /app
COPY --from=build /app ./
EXPOSE 8080
ENTRYPOINT ["dotnet", "ChainTrace.Api.dll"]

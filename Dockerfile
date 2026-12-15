FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish Verk.Host --configuration Release --output /app -p:UseAppHost=false

FROM docker:cli AS docker-cli

FROM mcr.microsoft.com/dotnet/aspnet:11.0
COPY --from=docker-cli /usr/local/bin/docker /usr/local/bin/docker
COPY --from=docker-cli /usr/local/libexec/docker/cli-plugins/docker-buildx /usr/local/libexec/docker/cli-plugins/docker-buildx
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "Verk.Host.dll"]

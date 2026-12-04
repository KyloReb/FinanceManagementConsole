# syntax=docker/dockerfile:1

# Build context must be the repository root:
#   docker build -f FMC/FMC/Dockerfile -t fmc-ui:<sha> .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY FMC.slnx ./
COPY FMC/FMC/FMC.csproj FMC/FMC/
COPY FMC/FMC.Client/FMC.Client.csproj FMC/FMC.Client/
COPY FMC.Application/FMC.Application.csproj FMC.Application/
COPY FMC.Domain/FMC.Domain.csproj FMC.Domain/
COPY FMC.Shared/FMC.Shared.csproj FMC.Shared/

RUN dotnet restore FMC/FMC/FMC.csproj

COPY FMC/ FMC/
COPY FMC.Application/ FMC.Application/
COPY FMC.Domain/ FMC.Domain/
COPY FMC.Shared/ FMC.Shared/

RUN dotnet publish FMC/FMC/FMC.csproj -c Release --no-restore -o /out/ui

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
RUN groupadd -r fmc && useradd -r -g fmc fmc
COPY --from=build /out/ui ./
RUN chown -R fmc:fmc /app
USER fmc

ENV ASPNETCORE_HTTP_PORTS=8080
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

ENTRYPOINT ["dotnet", "FMC.dll"]

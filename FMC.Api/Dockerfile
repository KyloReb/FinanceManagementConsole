# syntax=docker/dockerfile:1

# Build once. The resulting image is the release artifact that is promoted
# unchanged from test to production (retag + deploy, never rebuild).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY FMC.slnx ./
COPY FMC.Api/FMC.Api.csproj FMC.Api/
COPY FMC.Application/FMC.Application.csproj FMC.Application/
COPY FMC.Domain/FMC.Domain.csproj FMC.Domain/
COPY FMC.Infrastructure/FMC.Infrastructure.csproj FMC.Infrastructure/
COPY FMC.Shared/FMC.Shared.csproj FMC.Shared/

RUN dotnet restore FMC.Api/FMC.Api.csproj

COPY FMC.Api/ FMC.Api/
COPY FMC.Application/ FMC.Application/
COPY FMC.Domain/ FMC.Domain/
COPY FMC.Infrastructure/ FMC.Infrastructure/
COPY FMC.Shared/ FMC.Shared/

RUN dotnet publish FMC.Api/FMC.Api.csproj -c Release --no-restore -o /out/app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
RUN groupadd -r fmc && useradd -r -g fmc fmc
COPY --from=build /out/app ./
RUN chown -R fmc:fmc /app
USER fmc

ENV ASPNETCORE_HTTP_PORTS=8080
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

ENTRYPOINT ["dotnet", "FMC.Api.dll"]

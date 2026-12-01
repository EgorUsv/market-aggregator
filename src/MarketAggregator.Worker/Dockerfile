FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props ./
COPY src/MarketAggregator.Core/MarketAggregator.Core.csproj src/MarketAggregator.Core/
COPY src/MarketAggregator.Application/MarketAggregator.Application.csproj src/MarketAggregator.Application/
COPY src/MarketAggregator.Infrastructure/MarketAggregator.Infrastructure.csproj src/MarketAggregator.Infrastructure/
COPY src/MarketAggregator.Worker/MarketAggregator.Worker.csproj src/MarketAggregator.Worker/
RUN dotnet restore src/MarketAggregator.Worker/MarketAggregator.Worker.csproj

COPY src/ src/
RUN dotnet publish src/MarketAggregator.Worker/MarketAggregator.Worker.csproj \
    -c Release \
    -o /app/build \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

RUN chown -R 1654:1654 /app

COPY --from=build --chown=1654:1654 /app/build ./

ENV DOTNET_EnableDiagnostics=0 \
    DOTNET_gcServer=1 \
    ASPNETCORE_URLS=http://+:8080

EXPOSE 8080
USER 1654

STOPSIGNAL SIGTERM

ENTRYPOINT ["dotnet", "MarketAggregator.Worker.dll"]

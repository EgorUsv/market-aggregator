FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/MarketAggregator.Simulator/ src/MarketAggregator.Simulator/
RUN rm -rf src/MarketAggregator.Simulator/bin src/MarketAggregator.Simulator/obj

RUN dotnet restore src/MarketAggregator.Simulator/MarketAggregator.Simulator.csproj
RUN dotnet publish src/MarketAggregator.Simulator/MarketAggregator.Simulator.csproj \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

COPY --from=build --chown=1654:1654 /app/publish ./

ENV DOTNET_EnableDiagnostics=0 \
    DOTNET_gcServer=1

EXPOSE 8080
USER 1654
ENTRYPOINT ["dotnet", "MarketAggregator.Simulator.dll"]

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY global.json ./
COPY src/TradingBot.Domain/ src/TradingBot.Domain/
COPY src/TradingBot.Application/ src/TradingBot.Application/
COPY src/TradingBot.Infrastructure/ src/TradingBot.Infrastructure/
COPY src/TradingBot.Api/ src/TradingBot.Api/
RUN dotnet publish src/TradingBot.Api -c Release -o /publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /publish ./
RUN mkdir /data && chown app:app /data
ENV ASPNETCORE_HTTP_PORTS=8080
ENV ASPNETCORE_ENVIRONMENT=Production
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "TradingBot.Api.dll"]

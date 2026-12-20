FROM mcr.microsoft.com/dotnet/sdk:10.0.100 AS build
WORKDIR /src

COPY ["OrderService/OrderService.csproj", "OrderService/"]
COPY ["InventoryService/InventoryService.csproj", "InventoryService/"]
COPY ["InventoryService/Protos/inventory.proto", "InventoryService/Protos/"]
RUN dotnet restore "OrderService/OrderService.csproj"

COPY . .
RUN dotnet publish "OrderService/OrderService.csproj" \
    --configuration Release \
    --output /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

ENTRYPOINT ["dotnet", "OrderService.dll"]

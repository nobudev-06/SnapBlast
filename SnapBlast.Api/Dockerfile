
# Build the API
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY ["SnapBlast.Api.csproj", "./"]
RUN dotnet restore "SnapBlast.Api.csproj"

COPY . .
RUN dotnet publish "SnapBlast.Api.csproj" \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false

# Run the API
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

EXPOSE 10000

ENTRYPOINT ["sh", "-c", "dotnet SnapBlast.Api.dll --urls http://0.0.0.0:${PORT:-10000}"]

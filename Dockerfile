FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY ["PayCore.sln", "./"]
COPY ["src/PayCore.Api/PayCore.Api.csproj", "src/PayCore.Api/"]
COPY ["tests/PayCore.Tests.Unit/PayCore.Tests.Unit.csproj", "tests/PayCore.Tests.Unit/"]
COPY ["tests/PayCore.Tests.Integration/PayCore.Tests.Integration.csproj", "tests/PayCore.Tests.Integration/"]

RUN dotnet restore "PayCore.sln"

COPY . .
RUN dotnet publish "src/PayCore.Api/PayCore.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
COPY entrypoint.sh ./entrypoint.sh
RUN chmod +x ./entrypoint.sh

ENTRYPOINT ["./entrypoint.sh"]

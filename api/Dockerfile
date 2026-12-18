FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props JobRotator.slnx ./
COPY src/JobRotator.Api/JobRotator.Api.csproj src/JobRotator.Api/
RUN dotnet restore src/JobRotator.Api/JobRotator.Api.csproj
COPY src/ src/
RUN dotnet publish src/JobRotator.Api/JobRotator.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet","JobRotator.Api.dll"]

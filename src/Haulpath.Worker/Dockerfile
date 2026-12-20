FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/Haulpath.Worker -c Release -o /out
FROM mcr.microsoft.com/dotnet/runtime:11.0
WORKDIR /app
COPY --from=build /out .
USER $APP_UID
ENTRYPOINT ["dotnet","Haulpath.Worker.dll"]

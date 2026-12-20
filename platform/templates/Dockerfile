FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY services/__NAME__/src .
RUN dotnet publish -c Release -o /out
FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet","__NAME__.dll"]

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY . .
RUN dotnet publish src/Tonni.Web/Tonni.Web.csproj -c Release -o /publish/web
RUN dotnet publish src/Tonni.Worker/Tonni.Worker.csproj -c Release -o /publish/worker

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /publish/web ./web
COPY --from=build /publish/worker ./worker
WORKDIR /app/web
ENV ASPNETCORE_HTTP_PORTS=8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "/app/web/Tonni.Web.dll"]

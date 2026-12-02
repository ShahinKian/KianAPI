FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY ./publish ./
ENV ASPNETCORE_HTTP_PORTS=5002
EXPOSE 5002
ENTRYPOINT ["dotnet", "Kian.InternetRadio.Api.dll"]

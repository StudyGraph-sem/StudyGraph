FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY StudyGraph/StudyGraph.csproj StudyGraph/
RUN dotnet restore StudyGraph/StudyGraph.csproj
COPY StudyGraph/ StudyGraph/
RUN dotnet publish StudyGraph/StudyGraph.csproj -c Release --no-restore -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish/ .
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "StudyGraph.dll"]

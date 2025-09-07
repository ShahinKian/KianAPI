Write-Host "Create Directory" -ForegroundColor Green

mkdir Kian.Infrastructure
mkdir Kian.Microservices


Write-Host "Adding sln" -ForegroundColor blue
dotnet new sln 

cd Kian.Infrastructure

Write-Host "Adding Project to Infrastructure" -ForegroundColor Green

dotnet new classlib -n Kian.Core


Write-Host "Adding Project to Sln" -ForegroundColor yellow
cd..

dotnet sln add Kian.Infrastructure/Kian.Core/Kian.Core.csproj


Write-Host "dotnet restore" -ForegroundColor Green
dotnet restore

Write-Host "Finished" -ForegroundColor Green

# Step 1
#dotnet publish -c Release -o ./publish
##Step-2
#docker build -t internetradio -f Dockerfile .
#Change internetradio by another name for project

###step3 
#run container
#docker run -d -p 5002:5002 --name internetradio internetradio
#change port replace with 5002:5002






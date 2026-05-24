@echo off
echo Creating .NET Web API project...
dotnet new webapi -n OrbitAI.Backend
cd OrbitAI.Backend

echo Installing required packages...
dotnet add package Microsoft.EntityFrameworkCore.SqlServer
dotnet add package OpenAI --version 1.7.2
dotnet add package Microsoft.AspNetCore.Cors

echo Project created successfully!
echo Run 'dotnet run' to start the backend server
pause
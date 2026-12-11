// ============================================================================
// Project:     CoffeeNChill Canteen Management System (CLDV6212 PoE - Part 3 update)
// File:        CoffeeNChill.Gateway/Program.cs
// Author:      Aphiwe Njabulo Ndlovu (ST10449855) -  (Gateway & VPS)
// Collaborator: Olwethu Qiniso Zondi (ST10447525) -  (Functions & Storage)
// Disclosure:  AI assistance was used solely for structuring and formatting;
//              JWT authentication, RBAC, and Swagger configuration were verified
//              by the author.
// References:  Microsoft Learn, "Configure JWT bearer authentication in
//              ASP.NET Core" (https://learn.microsoft.com/en-us/aspnet/core/
//              security/authentication/jwt-authn); Microsoft Learn, "ASP.NET
//              Core web API documentation with Swagger / OpenAPI"
//              (https://learn.microsoft.com/en-us/aspnet/core/tutorials/
//              getting-started-with-swashbuckle)
// ============================================================================

using System;
using System.IO;
using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "CoffeeNChill API Gateway",
        Version = "v1",
        Description = "API Gateway for CoffeeNChill with JWT Bearer authentication and Role-Based Access Control (Admin, Staff, Customer)."
    });

    string xmlFilename = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    string xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFilename);
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath);
    }

    var jwtSecurityScheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Description = "Enter your JWT token below (or 'Bearer <token>').",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Reference = new OpenApiReference
        {
            Id = JwtBearerDefaults.AuthenticationScheme,
            Type = ReferenceType.SecurityScheme
        }
    };

    options.AddSecurityDefinition(jwtSecurityScheme.Reference.Id, jwtSecurityScheme);
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        { jwtSecurityScheme, Array.Empty<string>() }
    });
});

string jwtKey = builder.Configuration["Jwt:Key"]
    ?? Environment.GetEnvironmentVariable("Jwt__Key")
    ?? "SuperSecretKeyDefaultForDevelopmentOnly12345!";
string jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "CoffeeNChillGateway";
string jwtAudience = builder.Configuration["Jwt:Audience"] ?? "CoffeeNChillUsers";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            RoleClaimType = "role"
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "CoffeeNChill API Gateway v1");
    options.RoutePrefix = "swagger";
});

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
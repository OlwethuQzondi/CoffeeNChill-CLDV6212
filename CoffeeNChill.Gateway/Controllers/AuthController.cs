// ============================================================================
// Project:     CoffeeNChill Canteen Management System (CLDV6212 PoE - Part 3 updated)
// File:        CoffeeNChill.Gateway/Controllers/AuthController.cs
// Author:      Aphiwe Njabulo Ndlovu (ST10449855) - (Gateway & VPS)
// Collaborator: Olwethu Qiniso Zondi (ST10447525) - (Functions & Storage)
// Disclosure:  AI assistance was used solely for structuring and formatting;
//              authentication flow, hashing, and JWT issuance were verified by
//              the author.
// References:  Microsoft Learn, "Configure JWT bearer authentication in
//              ASP.NET Core" (https://learn.microsoft.com/en-us/aspnet/core/
//              security/authentication/jwt-authn); Microsoft Learn, "Get
//              started with Azure Table storage" (https://learn.microsoft.com/
//              en-us/azure/storage/tables/table-storage-quickstart-dotnet)
// ============================================================================

using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Azure;
using Azure.Data.Tables;
using CoffeeNChill.Gateway.DTOs;
using CoffeeNChill.Gateway.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace CoffeeNChill.Gateway.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly TableClient _usersTable;
        private readonly IConfiguration _configuration;
        private readonly ILogger<AuthController> _logger;
        private const string UsersTableName = "Users";

        public AuthController(IConfiguration configuration, ILogger<AuthController> logger)
        {
            _configuration = configuration;
            _logger = logger;

            string connStr = _configuration["AzureStorage:ConnectionString"]
                ?? _configuration["AzureWebJobsStorage"]
                ?? Environment.GetEnvironmentVariable("AzureStorage__ConnectionString")
                ?? "UseDevelopmentStorage=true";

            var serviceClient = new TableServiceClient(connStr);
            _usersTable = serviceClient.GetTableClient(UsersTableName);
            _usersTable.CreateIfNotExists();
        }

        /// <summary>Registers a new user account in the Users table.</summary>
        [HttpPost("register")]
        [AllowAnonymous]
        public async Task<IActionResult> Register([FromBody] RegisterDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Email) ||
                string.IsNullOrWhiteSpace(dto.Password) ||
                string.IsNullOrWhiteSpace(dto.Username))
            {
                return BadRequest(new { error = "Username, email, and password are required." });
            }

            if (dto.Password.Length < 6)
            {
                return BadRequest(new { error = "Password must be at least 6 characters long." });
            }

            string normalizedEmail = dto.Email.Trim().ToLowerInvariant();
            string requestedRole = string.IsNullOrWhiteSpace(dto.Role) ? "Customer" : dto.Role.Trim();

            // Prevent unauthenticated callers from self-assigning privileged Admin/Staff roles
            bool callerIsAdmin = User?.Identity?.IsAuthenticated == true && User.IsInRole("Admin");
            string assignedRole = (requestedRole.Equals("Admin", StringComparison.OrdinalIgnoreCase) ||
                                   requestedRole.Equals("Staff", StringComparison.OrdinalIgnoreCase)) && callerIsAdmin
                ? (requestedRole.Equals("Admin", StringComparison.OrdinalIgnoreCase) ? "Admin" : "Staff")
                : "Customer";

            try
            {
                await foreach (var existing in _usersTable.QueryAsync<UserProfileEntity>(u => u.RowKey == normalizedEmail))
                {
                    return Conflict(new { error = "A user with this email already exists." });
                }

                string passwordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password);
                var entity = new UserProfileEntity
                {
                    PartitionKey = assignedRole,
                    RowKey = normalizedEmail,
                    Username = dto.Username.Trim(),
                    FullName = string.IsNullOrWhiteSpace(dto.FullName) ? dto.Username.Trim() : dto.FullName.Trim(),
                    Email = normalizedEmail,
                    PasswordHash = passwordHash,
                    Role = assignedRole,
                    CreatedDate = DateTimeOffset.UtcNow
                };

                await _usersTable.AddEntityAsync(entity);
                _logger.LogInformation("Registered user {Email} with role {Role}.", normalizedEmail, assignedRole);

                var authResponse = GenerateJwtToken(entity);
                return CreatedAtAction(nameof(Login), new { email = entity.Email }, authResponse);
            }
            catch (RequestFailedException ex) when (ex.Status == 409)
            {
                return Conflict(new { error = "User already exists." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error registering user {Email}.", normalizedEmail);
                return StatusCode(500, new { error = "An error occurred while registering the user." });
            }
        }

        /// <summary>Authenticates a user and returns a signed JWT bearer token.</summary>
        [HttpPost("login")]
        [AllowAnonymous]
        public async Task<IActionResult> Login([FromBody] LoginDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Email) || string.IsNullOrWhiteSpace(dto.Password))
            {
                return BadRequest(new { error = "Email and password are required." });
            }

            string normalizedEmail = dto.Email.Trim().ToLowerInvariant();

            try
            {
                UserProfileEntity? user = null;
                await foreach (var item in _usersTable.QueryAsync<UserProfileEntity>(u => u.RowKey == normalizedEmail))
                {
                    user = item;
                    break;
                }

                if (user == null || !BCrypt.Net.BCrypt.Verify(dto.Password, user.PasswordHash))
                {
                    return Unauthorized(new { error = "Invalid email or password." });
                }

                return Ok(GenerateJwtToken(user));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during login for {Email}.", normalizedEmail);
                return StatusCode(500, new { error = "An error occurred during authentication." });
            }
        }

        private AuthResponseDto GenerateJwtToken(UserProfileEntity user)
        {
            string jwtKey = _configuration["Jwt:Key"]
                ?? Environment.GetEnvironmentVariable("Jwt__Key")
                ?? throw new InvalidOperationException("JWT signing key is not configured.");
            string issuer = _configuration["Jwt:Issuer"] ?? "CoffeeNChillGateway";
            string audience = _configuration["Jwt:Audience"] ?? "CoffeeNChillUsers";

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
            DateTime expiresAt = DateTime.UtcNow.AddHours(4);

            var claims = new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Email),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim(ClaimTypes.Name, user.Username),
                new Claim(ClaimTypes.Role, user.Role),
                new Claim("role", user.Role)
            };

            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                expires: expiresAt,
                signingCredentials: creds
            );

            string tokenString = new JwtSecurityTokenHandler().WriteToken(token);
            return new AuthResponseDto(tokenString, user.Username, user.Email, user.Role, expiresAt);
        }
    }
}
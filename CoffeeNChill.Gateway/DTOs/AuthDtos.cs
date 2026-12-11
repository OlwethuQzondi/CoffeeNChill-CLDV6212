// ============================================================================
// Project:     CoffeeNChill Canteen Management System (CLDV6212 PoE - Part 3 updated)
// File:        CoffeeNChill.Gateway/DTOs/AuthDtos.cs
// Author:      Aphiwe Njabulo Ndlovu (ST10449855) - (Gateway & VPS)
// Collaborator: Olwethu Qiniso Zondi (ST10447525) - (Functions & Storage)
// Disclosure:  AI assistance was used solely for structuring and formatting;
//              authentication DTO contracts were verified by the author.
// References:  Microsoft Learn, "Configure JWT bearer authentication in
//              ASP.NET Core" (https://learn.microsoft.com/en-us/aspnet/core/
//              security/authentication/jwt-authn)
// ============================================================================

namespace CoffeeNChill.Gateway.DTOs
{
    public record RegisterDto(
        string Username,
        string Email,
        string Password,
        string? FullName = null,
        string Role = "Customer"
    );

    public record LoginDto(string Email, string Password);

    public record AuthResponseDto(
        string Token,
        string Username,
        string Email,
        string Role,
        DateTime ExpiresAtUtc
    );
}
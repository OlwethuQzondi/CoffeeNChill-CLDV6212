// ============================================================================
// Project:     CoffeeNChill Canteen Management System (CLDV6212 PoE - Part 3 updated)
// File:        CoffeeNChill.Gateway/DTOs/MenuItemDtos.cs
// Author:      Aphiwe Njabulo Ndlovu (ST10449855) - (Gateway & VPS)
// Collaborator: Olwethu Qiniso Zondi (ST10447525) - (Functions & Storage)
// Disclosure:  AI assistance was used solely for structuring and formatting;
//              menu DTO contracts were verified by the author.
// References:  Microsoft Learn, "Create web APIs with ASP.NET Core"
//              (https://learn.microsoft.com/en-us/aspnet/core/web-api)
// ============================================================================

using System.Text.Json.Serialization;

namespace CoffeeNChill.Gateway.DTOs
{
    public class CreateMenuItemRequest
    {
        [JsonPropertyName("category")]
        public string Category { get; set; } = string.Empty;

        [JsonPropertyName("sku")]
        public string Sku { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("description")]
        public string Description { get; set; } = string.Empty;

        [JsonPropertyName("price")]
        public double Price { get; set; }

        [JsonPropertyName("isAvailable")]
        public bool IsAvailable { get; set; } = true;
    }

    public class UpdateMenuItemRequest
    {
        [JsonPropertyName("price")]
        public double Price { get; set; }

        [JsonPropertyName("isAvailable")]
        public bool IsAvailable { get; set; }
    }
}
// ============================================================================
// Project:     CoffeeNChill Canteen Management System (CLDV6212 PoE)
// File:        CoffeeNChillFunctions/DTOs/OrderDto.cs
// Author:      Olwethu Qiniso Zondi (ST10447525) - (Functions & Storage)
// Collaborator: Aphiwe Njabulo Ndlovu (ST10449855) -  (Gateway & VPS)
// Disclosure:  AI assistance was used solely for code structuring and formatting;
//              payload design and verification were completed by the author.
// References:  Microsoft Learn, "Guide for running C# Azure Functions in an
//              isolated worker process" (https://learn.microsoft.com/en-us/azure/
//              azure-functions/dotnet-isolated-process-guide)
// ============================================================================

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace CoffeeNChillFunctions.DTOs
{
    public class OrderDto
    {
        [JsonPropertyName("orderId")]
        public string OrderId { get; set; } = string.Empty;

        [JsonPropertyName("customerName")]
        public string CustomerName { get; set; } = string.Empty;

        [JsonPropertyName("selectedItemSKUs")]
        public List<string> SelectedItemSKUs { get; set; } = new();

        [JsonPropertyName("totalPrice")]
        public double TotalPrice { get; set; }

        [JsonPropertyName("orderTimestamp")]
        public string OrderTimestamp { get; set; } = string.Empty;
    }

    public class UpdateOrderStatusDto
    {
        [JsonPropertyName("status")]
        public string Status { get; set; } = string.Empty;
    }
}

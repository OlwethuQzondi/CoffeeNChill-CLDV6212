// ============================================================================
// Project:     CoffeeNChill Canteen Management System (CLDV6212 PoE)
// File:        CoffeeNChillFunctions/Models/OrderEntity.cs
// Author:      Olwethu Qiniso Zondi (ST10447525) -  (Functions & Storage)
// Collaborator: Aphiwe Njabulo Ndlovu (ST10449855) - (Gateway & VPS)
// Disclosure:  AI assistance was used solely for code structuring and formatting;
//              entity schema and verification were completed by the author.
// References:  Microsoft Learn, "Get started with Azure Table storage and the
//              Azure Storage Table SDK for .NET" (https://learn.microsoft.com/
//              en-us/azure/storage/tables/table-storage-quickstart-dotnet)
// ============================================================================

using System;
using Azure;
using Azure.Data.Tables;

namespace CoffeeNChillFunctions.Models
{
    public class OrderEntity : ITableEntity
    {
        public string PartitionKey { get; set; } = string.Empty; // OrderDate (yyyy-MM-dd)
        public string RowKey { get; set; } = string.Empty;       // OrderId
        public DateTimeOffset? Timestamp { get; set; }
        public ETag ETag { get; set; }

        public string CustomerName { get; set; } = string.Empty;
        public string SelectedItemSKUsJson { get; set; } = "[]";
        public double TotalPrice { get; set; }
        public string Status { get; set; } = "Received";
        public string OrderTimestamp { get; set; } = string.Empty;
    }
}

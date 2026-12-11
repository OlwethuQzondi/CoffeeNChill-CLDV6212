// ============================================================================
// Project:     CoffeeNChill Canteen Management System (CLDV6212 PoE - Part 3 updated)
// File:        CoffeeNChill.Gateway/Models/UserProfileEntity.cs
// Author:      Aphiwe Njabulo Ndlovu (ST10449855) - (Gateway & VPS)
// Collaborator: Olwethu Qiniso Zondi (ST10447525) - (Functions & Storage)
// Disclosure:  AI assistance was used solely for structuring and formatting;
//              table entity schema was verified by the author.
// References:  Microsoft Learn, "Get started with Azure Table storage and the
//              Azure Storage Table SDK for .NET" (https://learn.microsoft.com/
//              en-us/azure/storage/tables/table-storage-quickstart-dotnet)
// ============================================================================

using System;
using Azure;
using Azure.Data.Tables;

namespace CoffeeNChill.Gateway.Models
{
    public class UserProfileEntity : ITableEntity
    {
        public string PartitionKey { get; set; } = "Customer"; // "Admin", "Staff", or "Customer"
        public string RowKey { get; set; } = string.Empty;     // Normalized email address
        public string Username { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public string Role { get; set; } = "Customer";
        public DateTimeOffset CreatedDate { get; set; } = DateTimeOffset.UtcNow;
        public ETag ETag { get; set; } = ETag.All;
        public DateTimeOffset? Timestamp { get; set; }
    }
}
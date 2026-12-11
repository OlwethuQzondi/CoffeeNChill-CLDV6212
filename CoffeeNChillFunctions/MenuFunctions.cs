// ============================================================================
// Project:     CoffeeNChill Canteen Management System (CLDV6212 PoE - Part 1 Update)
// File:        CoffeeNChillFunctions/MenuFunctions.cs
// Author:      Olwethu Qiniso Zondi (ST10447525) - Half 1 (Functions & Storage)
// Collaborator: Aphiwe Njabulo Ndlovu (ST10449855) - Half 2 (Gateway & VPS)
// Disclosure:  AI assistance was used solely for code structuring and formatting;
//              validation rules, CRUD endpoints, and testing were verified by the author.
// References:  Microsoft Learn, "Get started with Azure Table storage and the
//              Azure Storage Table SDK for .NET" (https://learn.microsoft.com/
//              en-us/azure/storage/tables/table-storage-quickstart-dotnet);
//              Microsoft Learn, "Azure Functions HTTP trigger"
//              (https://learn.microsoft.com/en-us/azure/azure-functions/
//              functions-bindings-http-webhook-trigger)
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using Azure;
using Azure.Data.Tables;
using CoffeeNChillFunctions.DTOs;
using CoffeeNChillFunctions.Models;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CoffeeNChillFunctions
{
    public class MenuFunctions
    {
        private readonly ILogger<MenuFunctions> _logger;
        private readonly TableClient _tableClient;
        private const string TableName = "MenuItems";

        public MenuFunctions(IConfiguration configuration, ILoggerFactory loggerFactory)
        {
            _logger = loggerFactory.CreateLogger<MenuFunctions>();
            string connectionString = configuration["AzureWebJobsStorage"]
                ?? Environment.GetEnvironmentVariable("AzureWebJobsStorage")
                ?? "UseDevelopmentStorage=true";
            var serviceClient = new TableServiceClient(connectionString);
            _tableClient = serviceClient.GetTableClient(TableName);
            _tableClient.CreateIfNotExists();
        }

        // 1. CREATE Menu Item (POST /api/menu)
        [Function("CreateMenuItem")]
        public async Task<HttpResponseData> CreateMenuItem(
            [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "menu")] HttpRequestData req)
        {
            _logger.LogInformation("Creating a new menu item in {TableName}.", TableName);

            MenuItemDto? dto;
            try
            {
                string requestBody = await new StreamReader(req.Body).ReadToEndAsync();
                dto = JsonSerializer.Deserialize<MenuItemDto>(requestBody, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Malformed JSON received on POST /api/menu.");
                var badJson = req.CreateResponse(HttpStatusCode.BadRequest);
                await badJson.WriteAsJsonAsync(new { error = "Malformed JSON request body." });
                return badJson;
            }

            if (dto == null ||
                string.IsNullOrWhiteSpace(dto.Category) ||
                string.IsNullOrWhiteSpace(dto.Sku) ||
                string.IsNullOrWhiteSpace(dto.Name) ||
                dto.Price < 0)
            {
                var badResponse = req.CreateResponse(HttpStatusCode.BadRequest);
                await badResponse.WriteAsJsonAsync(new
                {
                    error = "Invalid payload. Category, Sku, Name are required, and Price must be >= 0."
                });
                return badResponse;
            }

            try
            {
                var entity = new MenuItemEntity
                {
                    PartitionKey = dto.Category.Trim(),
                    RowKey = dto.Sku.Trim(),
                    Name = dto.Name.Trim(),
                    Description = dto.Description?.Trim() ?? string.Empty,
                    Price = dto.Price,
                    IsAvailable = dto.IsAvailable
                };

                await _tableClient.UpsertEntityAsync(entity);

                var response = req.CreateResponse(HttpStatusCode.Created);
                await response.WriteAsJsonAsync(entity);
                return response;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to create menu item {Sku} in category {Category}.", dto.Sku, dto.Category);
                var serverError = req.CreateResponse(HttpStatusCode.InternalServerError);
                await serverError.WriteAsJsonAsync(new { error = "Failed to save menu item to storage." });
                return serverError;
            }
        }

        // 2. READ ALL Menu Items (GET /api/menu)
        [Function("GetAllMenuItems")]
        public async Task<HttpResponseData> GetAllMenuItems(
            [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "menu")] HttpRequestData req)
        {
            _logger.LogInformation("Retrieving all menu items from {TableName}.", TableName);

            try
            {
                var items = new List<MenuItemEntity>();
                await foreach (var item in _tableClient.QueryAsync<MenuItemEntity>())
                {
                    items.Add(item);
                }

                var response = req.CreateResponse(HttpStatusCode.OK);
                await response.WriteAsJsonAsync(items);
                return response;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve menu items from {TableName}.", TableName);
                var serverError = req.CreateResponse(HttpStatusCode.InternalServerError);
                await serverError.WriteAsJsonAsync(new { error = "Failed to retrieve menu items." });
                return serverError;
            }
        }

        // 3. READ Menu Items BY CATEGORY (GET /api/menu/category/{category})
        [Function("GetMenuItemsByCategory")]
        public async Task<HttpResponseData> GetMenuItemsByCategory(
            [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "menu/category/{category}")] HttpRequestData req,
            string category)
        {
            if (string.IsNullOrWhiteSpace(category))
            {
                var badRequest = req.CreateResponse(HttpStatusCode.BadRequest);
                await badRequest.WriteAsJsonAsync(new { error = "Category parameter is required." });
                return badRequest;
            }

            string decodedCategory = Uri.UnescapeDataString(category).Trim();
            _logger.LogInformation("Retrieving menu items for category: {Category}", decodedCategory);

            try
            {
                var items = new List<MenuItemEntity>();
                await foreach (var item in _tableClient.QueryAsync<MenuItemEntity>(e => e.PartitionKey == decodedCategory))
                {
                    items.Add(item);
                }

                var response = req.CreateResponse(HttpStatusCode.OK);
                await response.WriteAsJsonAsync(items);
                return response;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve menu items for category {Category}.", decodedCategory);
                var serverError = req.CreateResponse(HttpStatusCode.InternalServerError);
                await serverError.WriteAsJsonAsync(new { error = "Failed to filter menu items by category." });
                return serverError;
            }
        }

        // 4. UPDATE Menu Item (PUT /api/menu/{category}/{sku})
        [Function("UpdateMenuItem")]
        public async Task<HttpResponseData> UpdateMenuItem(
            [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "menu/{category}/{sku}")] HttpRequestData req,
            string category,
            string sku)
        {
            if (string.IsNullOrWhiteSpace(category) || string.IsNullOrWhiteSpace(sku))
            {
                var badRoute = req.CreateResponse(HttpStatusCode.BadRequest);
                await badRoute.WriteAsJsonAsync(new { error = "Category and SKU are required in the route." });
                return badRoute;
            }

            string decodedCategory = Uri.UnescapeDataString(category).Trim();
            string decodedSku = Uri.UnescapeDataString(sku).Trim();
            _logger.LogInformation("Updating menu item {Sku} in category {Category}.", decodedSku, decodedCategory);

            UpdateMenuItemDto? dto;
            try
            {
                string requestBody = await new StreamReader(req.Body).ReadToEndAsync();
                dto = JsonSerializer.Deserialize<UpdateMenuItemDto>(requestBody, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Malformed JSON on PUT /api/menu/{Category}/{Sku}.", decodedCategory, decodedSku);
                var badJson = req.CreateResponse(HttpStatusCode.BadRequest);
                await badJson.WriteAsJsonAsync(new { error = "Malformed JSON request body." });
                return badJson;
            }

            if (dto == null || dto.Price < 0)
            {
                var badPayload = req.CreateResponse(HttpStatusCode.BadRequest);
                await badPayload.WriteAsJsonAsync(new { error = "Valid update body with Price >= 0 is required." });
                return badPayload;
            }

            try
            {
                var existingEntity = await _tableClient.GetEntityAsync<MenuItemEntity>(decodedCategory, decodedSku);
                existingEntity.Value.Price = dto.Price;
                existingEntity.Value.IsAvailable = dto.IsAvailable;

                await _tableClient.UpdateEntityAsync(existingEntity.Value, ETag.All, TableUpdateMode.Replace);

                var response = req.CreateResponse(HttpStatusCode.OK);
                await response.WriteAsJsonAsync(existingEntity.Value);
                return response;
            }
            catch (RequestFailedException ex) when (ex.Status == 404)
            {
                var notFoundResponse = req.CreateResponse(HttpStatusCode.NotFound);
                await notFoundResponse.WriteAsJsonAsync(new { error = $"Menu item '{decodedSku}' in category '{decodedCategory}' not found." });
                return notFoundResponse;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating menu item {Sku} in category {Category}.", decodedSku, decodedCategory);
                var serverError = req.CreateResponse(HttpStatusCode.InternalServerError);
                await serverError.WriteAsJsonAsync(new { error = "Failed to update menu item." });
                return serverError;
            }
        }

        // 5. DELETE Menu Item (DELETE /api/menu/{category}/{sku})
        [Function("DeleteMenuItem")]
        public async Task<HttpResponseData> DeleteMenuItem(
            [HttpTrigger(AuthorizationLevel.Anonymous, "delete", Route = "menu/{category}/{sku}")] HttpRequestData req,
            string category,
            string sku)
        {
            if (string.IsNullOrWhiteSpace(category) || string.IsNullOrWhiteSpace(sku))
            {
                var badRoute = req.CreateResponse(HttpStatusCode.BadRequest);
                await badRoute.WriteAsJsonAsync(new { error = "Category and SKU are required in the route." });
                return badRoute;
            }

            string decodedCategory = Uri.UnescapeDataString(category).Trim();
            string decodedSku = Uri.UnescapeDataString(sku).Trim();
            _logger.LogInformation("Deleting menu item {Sku} from category {Category}.", decodedSku, decodedCategory);

            try
            {
                await _tableClient.DeleteEntityAsync(decodedCategory, decodedSku);
                var response = req.CreateResponse(HttpStatusCode.NoContent);
                return response;
            }
            catch (RequestFailedException ex) when (ex.Status == 404)
            {
                var notFoundResponse = req.CreateResponse(HttpStatusCode.NotFound);
                await notFoundResponse.WriteAsJsonAsync(new { error = $"Menu item '{decodedSku}' in category '{decodedCategory}' not found." });
                return notFoundResponse;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting menu item {Sku} from category {Category}.", decodedSku, decodedCategory);
                var serverError = req.CreateResponse(HttpStatusCode.InternalServerError);
                await serverError.WriteAsJsonAsync(new { error = "Failed to delete menu item." });
                return serverError;
            }
        }
    }
}

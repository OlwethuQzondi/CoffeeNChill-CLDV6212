// ============================================================================
// Project:     CoffeeNChill Canteen Management System (CLDV6212 PoE - Part 3 updated)
// File:        CoffeeNChill.Gateway/Controllers/MenuItemsController.cs
// Author:      Aphiwe Njabulo Ndlovu (ST10449855) -  (Gateway & VPS)
// Collaborator: Olwethu Qiniso Zondi (ST10447525) -  (Functions & Storage)
// Disclosure:  AI assistance was used solely for structuring and formatting;
//              RBAC policies and Azure Table CRUD integration were verified by
//              the author.
// References:  Microsoft Learn, "Role-based authorization in ASP.NET Core"
//              (https://learn.microsoft.com/en-us/aspnet/core/security/
//              authorization/roles); Microsoft Learn, "Get started with Azure
//              Table storage" (https://learn.microsoft.com/en-us/azure/
//              storage/tables/table-storage-quickstart-dotnet)
// ============================================================================

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Azure;
using Azure.Data.Tables;
using CoffeeNChill.Gateway.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CoffeeNChill.Gateway.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class MenuItemsController : ControllerBase
    {
        private readonly TableClient _menuTable;
        private readonly ILogger<MenuItemsController> _logger;
        private const string MenuTableName = "MenuItems";

        public MenuItemsController(IConfiguration configuration, ILogger<MenuItemsController> logger)
        {
            _logger = logger;
            string connStr = configuration["AzureStorage:ConnectionString"]
                ?? configuration["AzureWebJobsStorage"]
                ?? Environment.GetEnvironmentVariable("AzureStorage__ConnectionString")
                ?? "UseDevelopmentStorage=true";

            var serviceClient = new TableServiceClient(connStr);
            _menuTable = serviceClient.GetTableClient(MenuTableName);
            _menuTable.CreateIfNotExists();
        }

        /// <summary>Retrieves all menu items (publicly accessible).</summary>
        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> GetAll()
        {
            try
            {
                var items = new List<TableEntity>();
                await foreach (var entity in _menuTable.QueryAsync<TableEntity>())
                {
                    items.Add(entity);
                }
                return Ok(items);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve menu items in Gateway.");
                return StatusCode(500, new { error = "Failed to load menu items." });
            }
        }

        /// <summary>Retrieves menu items filtered by category (publicly accessible).</summary>
        [HttpGet("category/{category}")]
        [AllowAnonymous]
        public async Task<IActionResult> GetByCategory(string category)
        {
            if (string.IsNullOrWhiteSpace(category))
            {
                return BadRequest(new { error = "Category is required." });
            }

            string decodedCategory = Uri.UnescapeDataString(category).Trim();
            try
            {
                var items = new List<TableEntity>();
                await foreach (var entity in _menuTable.QueryAsync<TableEntity>(e => e.PartitionKey == decodedCategory))
                {
                    items.Add(entity);
                }
                return Ok(items);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve menu items for category {Category}.", decodedCategory);
                return StatusCode(500, new { error = "Failed to filter menu items by category." });
            }
        }

        /// <summary>Creates or upserts a menu item (Admin or Staff only).</summary>
        [HttpPost]
        [Authorize(Roles = "Admin,Staff")]
        public async Task<IActionResult> Create([FromBody] CreateMenuItemRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Category) ||
                string.IsNullOrWhiteSpace(request.Sku) ||
                string.IsNullOrWhiteSpace(request.Name) ||
                request.Price < 0)
            {
                return BadRequest(new { error = "Category, Sku, and Name are required, and Price must be >= 0." });
            }

            try
            {
                var entity = new TableEntity(request.Category.Trim(), request.Sku.Trim())
                {
                    ["Name"] = request.Name.Trim(),
                    ["Description"] = request.Description?.Trim() ?? string.Empty,
                    ["Price"] = request.Price,
                    ["IsAvailable"] = request.IsAvailable
                };

                await _menuTable.UpsertEntityAsync(entity);
                return CreatedAtAction(nameof(GetAll), new { category = entity.PartitionKey, sku = entity.RowKey }, entity);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to create menu item {Sku}.", request.Sku);
                return StatusCode(500, new { error = "Failed to create menu item." });
            }
        }

        /// <summary>Updates an existing menu item's price or availability (Admin or Staff only).</summary>
        [HttpPut("{category}/{sku}")]
        [Authorize(Roles = "Admin,Staff")]
        public async Task<IActionResult> Update(string category, string sku, [FromBody] UpdateMenuItemRequest request)
        {
            if (string.IsNullOrWhiteSpace(category) || string.IsNullOrWhiteSpace(sku) || request.Price < 0)
            {
                return BadRequest(new { error = "Valid category, sku, and Price >= 0 are required." });
            }

            string decodedCategory = Uri.UnescapeDataString(category).Trim();
            string decodedSku = Uri.UnescapeDataString(sku).Trim();

            try
            {
                var existing = await _menuTable.GetEntityAsync<TableEntity>(decodedCategory, decodedSku);
                existing.Value["Price"] = request.Price;
                existing.Value["IsAvailable"] = request.IsAvailable;

                await _menuTable.UpdateEntityAsync(existing.Value, ETag.All, TableUpdateMode.Replace);
                return Ok(existing.Value);
            }
            catch (RequestFailedException ex) when (ex.Status == 404)
            {
                return NotFound(new { error = $"Menu item '{decodedSku}' in '{decodedCategory}' not found." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to update menu item {Sku}.", decodedSku);
                return StatusCode(500, new { error = "Failed to update menu item." });
            }
        }

        /// <summary>Deletes a menu item from storage (Admin or Staff only).</summary>
        [HttpDelete("{category}/{sku}")]
        [Authorize(Roles = "Admin,Staff")]
        public async Task<IActionResult> Delete(string category, string sku)
        {
            if (string.IsNullOrWhiteSpace(category) || string.IsNullOrWhiteSpace(sku))
            {
                return BadRequest(new { error = "Category and sku are required." });
            }

            string decodedCategory = Uri.UnescapeDataString(category).Trim();
            string decodedSku = Uri.UnescapeDataString(sku).Trim();

            try
            {
                await _menuTable.DeleteEntityAsync(decodedCategory, decodedSku);
                return NoContent();
            }
            catch (RequestFailedException ex) when (ex.Status == 404)
            {
                return NotFound(new { error = $"Menu item '{decodedSku}' in '{decodedCategory}' not found." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to delete menu item {Sku}.", decodedSku);
                return StatusCode(500, new { error = "Failed to delete menu item." });
            }
        }
    }
}
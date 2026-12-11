// ============================================================================
// Project:     CoffeeNChill Canteen Management System (CLDV6212 PoE)
// File:        CoffeeNChillFunctions/OrderQueueFunctions.cs
// Author:      Olwethu Qiniso Zondi (ST10447525) -  (Functions & Storage)
// Collaborator: Aphiwe Njabulo Ndlovu (ST10449855) -  (Gateway & VPS)
// Disclosure:  AI assistance was used solely for code structuring and formatting;
//              endpoint logic, validation, and testing were completed by the author.
// References:  Microsoft Learn, "How to use Azure Queue storage from .NET"
//              (https://learn.microsoft.com/en-us/azure/storage/queues/
//              storage-dotnet-how-to-use-queues); Microsoft Learn, "Get started
//              with Azure Table storage" (https://learn.microsoft.com/en-us/
//              azure/storage/tables/table-storage-quickstart-dotnet)
// ============================================================================

using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Azure;
using Azure.Data.Tables;
using Azure.Storage.Queues;
using CoffeeNChillFunctions.DTOs;
using CoffeeNChillFunctions.Models;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CoffeeNChillFunctions
{
    public class OrderQueueFunctions
    {
        private readonly ILogger<OrderQueueFunctions> _logger;
        private readonly string _connectionString;
        private const string QueueName = "order-processing-queue";
        private const string OrdersTableName = "Orders";

        public OrderQueueFunctions(IConfiguration configuration, ILogger<OrderQueueFunctions> logger)
        {
            _logger = logger;
            _connectionString = configuration["AzureWebJobsStorage"]
                ?? Environment.GetEnvironmentVariable("AzureWebJobsStorage")
                ?? "UseDevelopmentStorage=true";
        }

        [Function("SendOrderToQueue")]
        public async Task<HttpResponseData> Run(
            [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "orders/queue")] HttpRequestData req)
        {
            _logger.LogInformation("Received request to enqueue order on {QueueName}.", QueueName);

            OrderDto? order;
            try
            {
                string requestBody = await new StreamReader(req.Body).ReadToEndAsync();
                order = JsonSerializer.Deserialize<OrderDto>(requestBody, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Invalid JSON payload received for order queue.");
                var badJson = req.CreateResponse(HttpStatusCode.BadRequest);
                await badJson.WriteAsJsonAsync(new { error = "Malformed JSON order payload." });
                return badJson;
            }

            if (order == null ||
                string.IsNullOrWhiteSpace(order.CustomerName) ||
                order.SelectedItemSKUs.Count == 0 ||
                order.TotalPrice <= 0)
            {
                var badRequest = req.CreateResponse(HttpStatusCode.BadRequest);
                await badRequest.WriteAsJsonAsync(new
                {
                    error = "Invalid order payload. customerName, non-empty selectedItemSKUs, and totalPrice > 0 are required."
                });
                return badRequest;
            }

            order.OrderId = string.IsNullOrWhiteSpace(order.OrderId)
                ? $"ORD-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}"
                : order.OrderId.Trim();

            order.OrderTimestamp = string.IsNullOrWhiteSpace(order.OrderTimestamp)
                ? DateTime.UtcNow.ToString("O")
                : order.OrderTimestamp;

            try
            {
                var queueClient = new QueueClient(_connectionString, QueueName);
                await queueClient.CreateIfNotExistsAsync();

                string jsonPayload = JsonSerializer.Serialize(order);
                string encodedPayload = Convert.ToBase64String(Encoding.UTF8.GetBytes(jsonPayload));
                await queueClient.SendMessageAsync(encodedPayload);

                _logger.LogInformation("Order {OrderId} queued to {QueueName}.", order.OrderId, QueueName);

                var created = req.CreateResponse(HttpStatusCode.Accepted);
                await created.WriteAsJsonAsync(new
                {
                    message = "Order queued for processing.",
                    queue = QueueName,
                    order
                });
                return created;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to enqueue order {OrderId} to {QueueName}.", order.OrderId, QueueName);
                var errorResponse = req.CreateResponse(HttpStatusCode.InternalServerError);
                await errorResponse.WriteAsJsonAsync(new { error = "Failed to enqueue order message." });
                return errorResponse;
            }
        }

        [Function("UpdateOrderStatus")]
        public async Task<HttpResponseData> UpdateStatus(
            [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "orders/{orderId}/status")] HttpRequestData req,
            string orderId)
        {
            string requestBody = await new StreamReader(req.Body).ReadToEndAsync();
            UpdateOrderStatusDto? dto;
            try
            {
                dto = JsonSerializer.Deserialize<UpdateOrderStatusDto>(requestBody, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
            }
            catch (JsonException)
            {
                var badJson = req.CreateResponse(HttpStatusCode.BadRequest);
                await badJson.WriteAsJsonAsync(new { error = "Invalid JSON body." });
                return badJson;
            }

            if (dto == null || string.IsNullOrWhiteSpace(dto.Status))
            {
                var badStatus = req.CreateResponse(HttpStatusCode.BadRequest);
                await badStatus.WriteAsJsonAsync(new { error = "Status is required." });
                return badStatus;
            }

            var tableClient = new TableClient(_connectionString, OrdersTableName);
            await tableClient.CreateIfNotExistsAsync();

            try
            {
                OrderEntity? foundEntity = null;
                await foreach (var entity in tableClient.QueryAsync<OrderEntity>(e => e.RowKey == orderId))
                {
                    foundEntity = entity;
                    break;
                }

                if (foundEntity == null)
                {
                    var notFound = req.CreateResponse(HttpStatusCode.NotFound);
                    await notFound.WriteAsJsonAsync(new { error = $"Order '{orderId}' not found." });
                    return notFound;
                }

                foundEntity.Status = dto.Status.Trim();
                await tableClient.UpdateEntityAsync(foundEntity, foundEntity.ETag, TableUpdateMode.Replace);

                var ok = req.CreateResponse(HttpStatusCode.OK);
                await ok.WriteAsJsonAsync(new
                {
                    message = "Order status updated.",
                    orderId,
                    partitionKey = foundEntity.PartitionKey,
                    status = foundEntity.Status
                });
                return ok;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating status for order {OrderId}.", orderId);
                var serverError = req.CreateResponse(HttpStatusCode.InternalServerError);
                await serverError.WriteAsJsonAsync(new { error = "Failed to update order status." });
                return serverError;
            }
        }
    }
}

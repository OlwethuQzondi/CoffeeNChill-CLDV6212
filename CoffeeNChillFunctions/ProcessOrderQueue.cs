// ============================================================================
// Project:     CoffeeNChill Canteen Management System (CLDV6212 PoE)
// File:        CoffeeNChillFunctions/ProcessOrderQueue.cs
// Author:      Olwethu Qiniso Zondi (ST10447525) -  (Functions & Storage)
// Collaborator: Aphiwe Njabulo Ndlovu (ST10449855) -  (Gateway & VPS)
// Disclosure:  AI assistance was used solely for code structuring and formatting;
//              queue trigger workflow and lifecycle logic were completed by the author.
// References:  Microsoft Learn, "Azure Queue storage trigger for Azure
//              Functions" (https://learn.microsoft.com/en-us/azure/azure-
//              functions/functions-bindings-storage-queue-trigger); Microsoft
//              Learn, "Get started with Azure Table storage"
//              (https://learn.microsoft.com/en-us/azure/storage/tables/
//              table-storage-quickstart-dotnet)
// ============================================================================

using System;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Azure.Data.Tables;
using CoffeeNChillFunctions.DTOs;
using CoffeeNChillFunctions.Models;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CoffeeNChillFunctions
{
    public class ProcessOrderQueue
    {
        private readonly ILogger<ProcessOrderQueue> _logger;
        private readonly string _connectionString;
        private const string TableName = "Orders";

        public ProcessOrderQueue(IConfiguration configuration, ILogger<ProcessOrderQueue> logger)
        {
            _logger = logger;
            _connectionString = configuration["AzureWebJobsStorage"]
                ?? Environment.GetEnvironmentVariable("AzureWebJobsStorage")
                ?? "UseDevelopmentStorage=true";
        }

        [Function("ProcessOrderQueue")]
        public async Task Run(
            [QueueTrigger("order-processing-queue", Connection = "AzureWebJobsStorage")] string queueMessage)
        {
            _logger.LogInformation("[QueueTrigger] Received message from order-processing-queue.");

            if (string.IsNullOrWhiteSpace(queueMessage))
            {
                _logger.LogError("Empty queue message received in ProcessOrderQueue.");
                throw new InvalidOperationException("Queue message payload cannot be empty.");
            }

            OrderDto? order = TryDeserializeOrder(queueMessage);
            if (order == null || string.IsNullOrWhiteSpace(order.OrderId))
            {
                _logger.LogError("Failed to deserialize queue message into a valid OrderDto: {Payload}", queueMessage);
                throw new InvalidOperationException("Invalid OrderDto payload; routing to poison queue after retries.");
            }

            try
            {
                var tableClient = new TableClient(_connectionString, TableName);
                await tableClient.CreateIfNotExistsAsync();

                string orderDate = DateTime.UtcNow.ToString("yyyy-MM-dd");
                var orderEntity = new OrderEntity
                {
                    PartitionKey = orderDate,
                    RowKey = order.OrderId,
                    CustomerName = order.CustomerName,
                    SelectedItemSKUsJson = JsonSerializer.Serialize(order.SelectedItemSKUs),
                    TotalPrice = order.TotalPrice,
                    Status = "Received",
                    OrderTimestamp = string.IsNullOrWhiteSpace(order.OrderTimestamp)
                        ? DateTime.UtcNow.ToString("O")
                        : order.OrderTimestamp
                };

                await tableClient.UpsertEntityAsync(orderEntity);
                _logger.LogInformation("Order {OrderId} ({PartitionKey}) status: Received", order.OrderId, orderDate);

                string[] lifecycleStatuses = ["Preparing", "Ready", "Collected"];
                foreach (var nextStatus in lifecycleStatuses)
                {
                    await Task.Delay(1000);
                    orderEntity.Status = nextStatus;
                    await tableClient.UpsertEntityAsync(orderEntity);
                    _logger.LogInformation("Order {OrderId} ({PartitionKey}) status: {Status}", order.OrderId, orderDate, nextStatus);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing order {OrderId} in ProcessOrderQueue. Throwing to trigger retry/poison queue.", order.OrderId);
                throw;
            }
        }

        private static OrderDto? TryDeserializeOrder(string rawMessage)
        {
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            try
            {
                return JsonSerializer.Deserialize<OrderDto>(rawMessage.Trim(), options);
            }
            catch (JsonException)
            {
                try
                {
                    string decoded = Encoding.UTF8.GetString(Convert.FromBase64String(rawMessage.Trim()));
                    return JsonSerializer.Deserialize<OrderDto>(decoded, options);
                }
                catch
                {
                    return null;
                }
            }
        }
    }
}

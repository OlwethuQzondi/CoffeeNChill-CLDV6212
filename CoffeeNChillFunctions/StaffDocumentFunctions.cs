// ============================================================================
// Project:     CoffeeNChill Canteen Management System (CLDV6212 PoE - Part 1 Updated)
// File:        CoffeeNChillFunctions/StaffDocumentFunctions.cs
// Author:      Olwethu Qiniso Zondi (ST10447525) -  (Functions & Storage)
// Collaborator: Aphiwe Njabulo Ndlovu (ST10449855) - (Gateway & VPS)
// Disclosure:  AI assistance was used solely for code structuring and formatting;
//              document upload/list/download logic and validation were verified
//              by the author.
// References:  Microsoft Learn, "Quickstart: Azure Blob Storage library for
//              .NET" (https://learn.microsoft.com/en-us/azure/storage/blobs/
//              storage-quickstart-blobs-dotnet); Microsoft Learn, "Azure
//              Functions HTTP trigger" (https://learn.microsoft.com/en-us/
//              azure/azure-functions/functions-bindings-http-webhook-trigger)
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using CoffeeNChillFunctions.DTOs;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CoffeeNChillFunctions
{
    public class StaffDocumentFunctions
    {
        private readonly ILogger<StaffDocumentFunctions> _logger;
        private readonly string _connectionString;
        private const string ContainerName = "staff-docs";
        private const long MaxFileSizeBytes = 10 * 1024 * 1024; // 10 MB limit

        private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            "application/pdf",
            "text/plain",
            "text/csv",
            "application/json",
            "image/png",
            "image/jpeg",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
        };

        private static readonly Dictionary<string, string> ExtensionToContentType = new(StringComparer.OrdinalIgnoreCase)
        {
            { ".pdf", "application/pdf" },
            { ".txt", "text/plain" },
            { ".csv", "text/csv" },
            { ".json", "application/json" },
            { ".png", "image/png" },
            { ".jpg", "image/jpeg" },
            { ".jpeg", "image/jpeg" },
            { ".docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document" }
        };

        public StaffDocumentFunctions(IConfiguration configuration, ILogger<StaffDocumentFunctions> logger)
        {
            _logger = logger;
            _connectionString = configuration["AzureWebJobsStorage"]
                ?? Environment.GetEnvironmentVariable("AzureWebJobsStorage")
                ?? "UseDevelopmentStorage=true";
        }

        private async Task<BlobContainerClient> GetContainerClientAsync()
        {
            var serviceClient = new BlobServiceClient(_connectionString);
            var containerClient = serviceClient.GetBlobContainerClient(ContainerName);
            await containerClient.CreateIfNotExistsAsync();
            return containerClient;
        }

        // 1. UPLOAD Staff Document (POST /api/documents/upload)
        [Function("UploadStaffDocument")]
        public async Task<HttpResponseData> UploadStaffDocument(
            [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "documents/upload")] HttpRequestData req)
        {
            _logger.LogInformation("Processing staff document upload request.");

            try
            {
                string queryFileName = req.Query["fileName"] ?? string.Empty;
                string contentTypeHeader = req.Headers.TryGetValues("Content-Type", out var ctValues)
                    ? ctValues.FirstOrDefault() ?? string.Empty
                    : string.Empty;

                byte[] fileBytes;
                string resolvedFileName;
                string resolvedContentType;

                if (contentTypeHeader.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase))
                {
                    var parsed = await ExtractMultipartFileAsync(req.Body, contentTypeHeader);
                    if (parsed == null || parsed.Value.Data.Length == 0)
                    {
                        var badMultipart = req.CreateResponse(HttpStatusCode.BadRequest);
                        await badMultipart.WriteAsJsonAsync(new { error = "No valid file part found in multipart/form-data payload." });
                        return badMultipart;
                    }

                    fileBytes = parsed.Value.Data;
                    resolvedFileName = !string.IsNullOrWhiteSpace(queryFileName)
                        ? queryFileName.Trim()
                        : (!string.IsNullOrWhiteSpace(parsed.Value.FileName) ? parsed.Value.FileName : $"doc_{Guid.NewGuid():N}.pdf");
                    resolvedContentType = !string.IsNullOrWhiteSpace(parsed.Value.ContentType)
                        ? parsed.Value.ContentType
                        : ResolveContentType(resolvedFileName, contentTypeHeader);
                }
                else
                {
                    using var ms = new MemoryStream();
                    await req.Body.CopyToAsync(ms);
                    fileBytes = ms.ToArray();

                    if (fileBytes.Length == 0)
                    {
                        var emptyBody = req.CreateResponse(HttpStatusCode.BadRequest);
                        await emptyBody.WriteAsJsonAsync(new { error = "Document upload body cannot be empty." });
                        return emptyBody;
                    }

                    resolvedFileName = string.IsNullOrWhiteSpace(queryFileName)
                        ? $"doc_{Guid.NewGuid():N}.txt"
                        : queryFileName.Trim();
                    resolvedContentType = ResolveContentType(resolvedFileName, contentTypeHeader);
                }

                if (fileBytes.Length > MaxFileSizeBytes)
                {
                    var tooLarge = req.CreateResponse(HttpStatusCode.BadRequest);
                    await tooLarge.WriteAsJsonAsync(new { error = $"File exceeds maximum allowed size of {MaxFileSizeBytes} bytes." });
                    return tooLarge;
                }

                if (!AllowedContentTypes.Contains(resolvedContentType))
                {
                    _logger.LogWarning("Rejected upload for {FileName} due to unsupported MIME type {ContentType}.", resolvedFileName, resolvedContentType);
                    var badMime = req.CreateResponse(HttpStatusCode.BadRequest);
                    await badMime.WriteAsJsonAsync(new
                    {
                        error = $"Unsupported MIME type '{resolvedContentType}'. Allowed types: {string.Join(", ", AllowedContentTypes)}"
                    });
                    return badMime;
                }

                string safeFileName = Path.GetFileName(resolvedFileName);
                var containerClient = await GetContainerClientAsync();
                var blobClient = containerClient.GetBlobClient(safeFileName);

                using var uploadStream = new MemoryStream(fileBytes);
                var uploadOptions = new BlobUploadOptions
                {
                    HttpHeaders = new BlobHttpHeaders { ContentType = resolvedContentType },
                    Metadata = new Dictionary<string, string>
                    {
                        { "UploadedAtUtc", DateTimeOffset.UtcNow.ToString("O") },
                        { "OriginalFileName", safeFileName }
                    }
                };

                await blobClient.UploadAsync(uploadStream, uploadOptions);
                var props = await blobClient.GetPropertiesAsync();

                var dto = new StaffDocumentDto
                {
                    FileName = safeFileName,
                    SizeInBytes = props.Value.ContentLength,
                    ContentType = props.Value.ContentType ?? resolvedContentType,
                    LastModified = props.Value.LastModified
                };

                _logger.LogInformation("Uploaded staff document {FileName} ({Size} bytes) to {Container}.", safeFileName, dto.SizeInBytes, ContainerName);

                var created = req.CreateResponse(HttpStatusCode.Created);
                await created.WriteAsJsonAsync(dto);
                return created;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error uploading staff document.");
                var serverError = req.CreateResponse(HttpStatusCode.InternalServerError);
                await serverError.WriteAsJsonAsync(new { error = "Failed to upload staff document." });
                return serverError;
            }
        }

        // 2. LIST Staff Documents (GET /api/documents)
        [Function("ListStaffDocuments")]
        public async Task<HttpResponseData> ListStaffDocuments(
            [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "documents")] HttpRequestData req)
        {
            _logger.LogInformation("Listing staff documents from {Container}.", ContainerName);

            try
            {
                var containerClient = await GetContainerClientAsync();
                var documents = new List<StaffDocumentDto>();

                await foreach (BlobItem blob in containerClient.GetBlobsAsync(BlobTraits.Metadata))
                {
                    documents.Add(new StaffDocumentDto
                    {
                        FileName = blob.Name,
                        SizeInBytes = blob.Properties.ContentLength ?? 0,
                        ContentType = blob.Properties.ContentType ?? "application/octet-stream",
                        LastModified = blob.Properties.LastModified
                    });
                }

                var ok = req.CreateResponse(HttpStatusCode.OK);
                await ok.WriteAsJsonAsync(documents);
                return ok;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to list staff documents from {Container}.", ContainerName);
                var serverError = req.CreateResponse(HttpStatusCode.InternalServerError);
                await serverError.WriteAsJsonAsync(new { error = "Failed to list staff documents." });
                return serverError;
            }
        }

        // 3. DOWNLOAD Staff Document (GET /api/documents/download/{fileName})
        [Function("DownloadStaffDocument")]
        public async Task<HttpResponseData> DownloadStaffDocument(
            [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "documents/download/{fileName}")] HttpRequestData req,
            string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                var badName = req.CreateResponse(HttpStatusCode.BadRequest);
                await badName.WriteAsJsonAsync(new { error = "File name is required." });
                return badName;
            }

            string safeFileName = Path.GetFileName(Uri.UnescapeDataString(fileName));
            _logger.LogInformation("Downloading staff document {FileName} from {Container}.", safeFileName, ContainerName);

            try
            {
                var containerClient = await GetContainerClientAsync();
                var blobClient = containerClient.GetBlobClient(safeFileName);

                if (!await blobClient.ExistsAsync())
                {
                    var notFound = req.CreateResponse(HttpStatusCode.NotFound);
                    await notFound.WriteAsJsonAsync(new { error = $"Document '{safeFileName}' not found." });
                    return notFound;
                }

                var props = await blobClient.GetPropertiesAsync();
                var response = req.CreateResponse(HttpStatusCode.OK);
                response.Headers.Add("Content-Type", props.Value.ContentType ?? "application/octet-stream");
                response.Headers.Add("Content-Disposition", $"attachment; filename=\"{safeFileName}\"");

                var stream = await blobClient.OpenReadAsync();
                await stream.CopyToAsync(response.Body);
                await stream.DisposeAsync();
                return response;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to download staff document {FileName}.", safeFileName);
                var serverError = req.CreateResponse(HttpStatusCode.InternalServerError);
                await serverError.WriteAsJsonAsync(new { error = "Failed to download staff document." });
                return serverError;
            }
        }

        private static string ResolveContentType(string fileName, string headerContentType)
        {
            string ext = Path.GetExtension(fileName);
            if (!string.IsNullOrEmpty(ext) && ExtensionToContentType.TryGetValue(ext, out var mappedMime))
            {
                return mappedMime;
            }

            if (!string.IsNullOrWhiteSpace(headerContentType) && !headerContentType.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase))
            {
                return headerContentType.Split(';')[0].Trim();
            }

            return "application/octet-stream";
        }

        private static async Task<(string FileName, string ContentType, byte[] Data)?> ExtractMultipartFileAsync(
            Stream body, string contentTypeHeader)
        {
            var boundaryMatch = Regex.Match(contentTypeHeader, @"boundary=(?:""([^""]+)""|([^\s;]+))", RegexOptions.IgnoreCase);
            if (!boundaryMatch.Success)
            {
                return null;
            }

            string boundary = boundaryMatch.Groups[1].Success ? boundaryMatch.Groups[1].Value : boundaryMatch.Groups[2].Value;
            using var ms = new MemoryStream();
            await body.CopyToAsync(ms);
            byte[] rawBytes = ms.ToArray();

            string rawText = Encoding.Latin1.GetString(rawBytes);
            string delimiter = "--" + boundary;
            string[] parts = rawText.Split(new[] { delimiter }, StringSplitOptions.RemoveEmptyEntries);

            foreach (var part in parts)
            {
                if (part.StartsWith("--") || !part.Contains("filename=", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                int headerEnd = part.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (headerEnd < 0)
                {
                    continue;
                }

                string headersSection = part[..headerEnd];
                string fileNameMatch = Regex.Match(headersSection, @"filename=""?([^"";\r\n]+)""?", RegexOptions.IgnoreCase).Groups[1].Value;
                string partContentType = Regex.Match(headersSection, @"Content-Type:\s*([^\r\n;]+)", RegexOptions.IgnoreCase).Groups[1].Value.Trim();

                int bodyStart = headerEnd + 4;
                int bodyEnd = part.Length;
                if (bodyEnd >= 2 && part[bodyEnd - 2] == '\r' && part[bodyEnd - 1] == '\n')
                {
                    bodyEnd -= 2;
                }

                if (bodyEnd <= bodyStart)
                {
                    continue;
                }

                string fileBodyString = part[bodyStart..bodyEnd];
                byte[] fileData = Encoding.Latin1.GetBytes(fileBodyString);
                return (fileNameMatch, partContentType, fileData);
            }

            return null;
        }
    }
}

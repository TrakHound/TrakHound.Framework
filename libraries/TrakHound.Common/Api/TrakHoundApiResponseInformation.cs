// Copyright (c) 2025 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.IO;
using System.Text.Json.Serialization;

namespace TrakHound.Api
{
    /// <summary>
    /// Information describing a Response an Api Endpoint can return
    /// </summary>
    public class TrakHoundApiResponseInformation
    {
        /// <summary>
        /// The HTTP Status Code of the Response
        /// </summary>
        [JsonPropertyName("statusCode")]
        public int StatusCode { get; set; }

        /// <summary>
        /// The Content Type of the Response ("text/plain" for string, "application/octet-stream" for byte[] and Stream, otherwise "application/json". Null when the Response has no content)
        /// </summary>
        [JsonPropertyName("contentType")]
        public string ContentType { get; set; }

        /// <summary>
        /// The Schema of the Response Content (only set for "application/json" Responses)
        /// </summary>
        [JsonPropertyName("schema")]
        public TrakHoundApiSchemaInformation Schema { get; set; }


        /// <summary>
        /// When the Endpoint returns this Response, or what it holds
        /// </summary>
        [JsonPropertyName("description")]
        public string Description { get; set; }


        /// <summary>
        /// Creates the Information for a Response with the specified Status Code and Content Type (null when the Response has no content)
        /// </summary>
        public static TrakHoundApiResponseInformation Create(int statusCode, Type objectType, string description = null)
        {
            var responseInformation = new TrakHoundApiResponseInformation();
            responseInformation.StatusCode = statusCode;
            responseInformation.Description = !string.IsNullOrWhiteSpace(description) ? description : null;

            if (objectType != null)
            {
                // The same Content Types as the OpenAPI Document (and as TrakHoundApiResponse.Ok sends them)
                if (objectType == typeof(string))
                {
                    responseInformation.ContentType = "text/plain";
                }
                else if (objectType == typeof(byte[]) || typeof(Stream).IsAssignableFrom(objectType))
                {
                    responseInformation.ContentType = "application/octet-stream";
                }
                else
                {
                    responseInformation.ContentType = "application/json";
                    responseInformation.Schema = TrakHoundApiSchemaInformation.Create(objectType);
                }
            }

            return responseInformation;
        }
    }
}

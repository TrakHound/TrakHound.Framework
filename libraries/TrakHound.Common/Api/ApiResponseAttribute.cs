// Copyright (c) 2025 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;

namespace TrakHound.Api
{
    /// <summary>
    /// Describes a Response an Endpoint can return (shown in the Api Information and OpenAPI Document). Endpoints return TrakHoundApiResponse,
    /// so this is the only way a client (or an AI agent) can learn what an Endpoint returns
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public class ApiResponseAttribute : Attribute
    {
        /// <summary>
        /// The HTTP Status Code of the Response
        /// </summary>
        public int StatusCode { get; set; }

        /// <summary>
        /// The Type of the Response Content (null when the Response has no content). string is text/plain, byte[] and Stream are
        /// application/octet-stream, and anything else is application/json
        /// </summary>
        public Type ReturnType { get; set; }

        /// <summary>
        /// When the Endpoint returns this Response, or what it holds (ex. "There's no Proposal with that ID")
        /// </summary>
        public string Description { get; set; }


        /// <summary>
        /// Describes a Response with the specified Status Code and no content
        /// </summary>
        public ApiResponseAttribute(int statusCode)
        {
            StatusCode = statusCode;
        }

        /// <summary>
        /// Describes a Response with the specified Status Code and Content Type
        /// </summary>
        public ApiResponseAttribute(int statusCode, Type returnType)
        {
            StatusCode = statusCode;
            ReturnType = returnType;
        }
    }
}

// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using TrakHound.Api;

namespace TrakHound.Common.Tests
{
    /// <summary>
    /// The Responses that the Api Information and the OpenAPI Document read from ApiResponse attributes
    /// </summary>
    public class TrakHoundApiResponseInformationTests
    {
        public class Item
        {
            public string ID { get; set; }

            [JsonPropertyName("display_name")]
            public string Name { get; set; }

            [JsonIgnore]
            public string Secret { get; set; }

            public TimeSpan Duration { get; set; }

            public DateTimeOffset? Updated { get; set; }

            public bool Enabled { get; set; }

            public List<Item> Children { get; set; }

            public Dictionary<string, string> Tags { get; set; }

            public static Item Default { get; set; }
        }

        public class TestController : TrakHoundApiController
        {
            [ApiGet("items", Description = "Lists the Items.")]
            [ApiResponse(404, Description = "There are no Items")]
            [ApiResponse(200, typeof(IEnumerable<Item>), Description = "The Items")]
            public Task<TrakHoundApiResponse> GetItems() => Task.FromResult(new TrakHoundApiResponse(200));

            [ApiGet("items/{id}/name", Description = "Gets an Item's name.")]
            [ApiResponse(200, typeof(string))]
            public Task<TrakHoundApiResponse> GetName([FromRoute(Description = "The Item ID")] string id) => Task.FromResult(new TrakHoundApiResponse(200));

            [ApiGet("status", Description = "Gets the status.")]
            public Task<TrakHoundApiResponse> GetStatus() => Task.FromResult(new TrakHoundApiResponse(200));
        }


        private static TrakHoundApiEndpointInformation GetEndpoint(string route)
        {
            var configuration = new TrakHoundApiConfiguration { Id = "test", Route = "test" };
            return TrakHoundApiInformationFactory.GetEndpointInformation(configuration, typeof(TestController)).Single(o => o.Route == route);
        }

        private static JsonObject GetOpenApiResponses(string path)
        {
            var configuration = new TrakHoundApiConfiguration { Id = "test", Route = "/api/test", PackageId = "Test.Package", PackageVersion = "1.0.0" };
            var document = TrakHoundApiOpenApi.Create(configuration, null, new[] { typeof(TestController) });
            return document["paths"][path]["get"]["responses"].AsObject();
        }


        [Fact]
        public void Information_HasEachResponse_InStatusCodeOrder()
        {
            var responses = GetEndpoint("/items").Responses.ToList();

            Assert.Equal(new[] { 200, 404 }, responses.Select(o => o.StatusCode));
            Assert.Equal("The Items", responses[0].Description);
            Assert.Equal("application/json", responses[0].ContentType);

            // A Response without content is kept (it says when the Endpoint returns it)
            Assert.Equal("There are no Items", responses[1].Description);
            Assert.Null(responses[1].ContentType);
            Assert.Null(responses[1].Schema);
        }

        [Fact]
        public void Information_TextResponse_IsTextPlain()
        {
            var response = GetEndpoint("/items/{id}/name").Responses.Single();

            Assert.Equal("text/plain", response.ContentType);
            Assert.Null(response.Schema);
            Assert.Null(response.Description);
        }

        [Fact]
        public void Schema_Collection_DescribesItsItems()
        {
            var schema = GetEndpoint("/items").Responses.First().Schema;

            Assert.Equal("Item[]", schema.Name);

            var properties = schema.Properties.ToDictionary(o => o.Name);

            // The names TrakHound's JSON options write, without ignored and static Properties
            Assert.Equal(new[] { "id", "display_name", "duration", "updated", "enabled", "children", "tags" }, schema.Properties.Select(o => o.Name));
            Assert.Equal(TrakHoundApiSchemaDataType.String, properties["duration"].DataType);
            Assert.Equal(TrakHoundApiSchemaDataType.Timestamp, properties["updated"].DataType);
            Assert.Equal(TrakHoundApiSchemaDataType.Boolean, properties["enabled"].DataType);
            Assert.Equal(TrakHoundApiSchemaDataType.Object, properties["tags"].DataType);
            Assert.Null(properties["tags"].Properties);
        }

        [Fact]
        public void Schema_RecursiveType_Ends()
        {
            var children = GetEndpoint("/items").Responses.First().Schema.Properties.Single(o => o.Name == "children");

            // Item contains Items: it's described once, not until the stack overflows
            Assert.Equal(TrakHoundApiSchemaDataType.Array, children.DataType);
            Assert.Null(children.Properties);
        }

        [Fact]
        public void OpenApi_UsesTheResponses()
        {
            var responses = GetOpenApiResponses("/items");

            Assert.Equal("The Items", responses["200"]["description"].GetValue<string>());
            Assert.NotNull(responses["200"]["content"]["application/json"]["schema"]);
            Assert.Equal("There are no Items", responses["404"]["description"].GetValue<string>());
            Assert.Null(responses["404"]["content"]);

            // Without a Description, the Status Code's
            Assert.Equal("OK", GetOpenApiResponses("/items/{id}/name")["200"]["description"].GetValue<string>());
        }

        [Fact]
        public void OpenApi_WithoutResponses_DescribesOk()
        {
            var responses = GetOpenApiResponses("/status");

            Assert.Single(responses);
            Assert.Null(responses["200"]["content"]);
        }
    }
}

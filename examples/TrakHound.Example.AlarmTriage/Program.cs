using TrakHound.Debug;
using TrakHound.Example.AlarmTriage;

// Run the agent once without an Instance and print the Response. It reads the Time Series and Logs of the Instance in
// trakhound.debug.json, and each Run is billed to the anthropicApiKey there. The input Parameters are the JSON in the
// first argument (ex. dotnet run -- "{\"machine\":\"press-1\",\"alarm\":\"High temperature\"}"), or "input" in trakhound.debug.json
var host = await TrakHoundDebugHost.Create();
return await host.RunFunction<Function>(args);

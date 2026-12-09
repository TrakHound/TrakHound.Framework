using System.Threading.Tasks;
using TrakHound;
using TrakHound.Api;

public class Controller : TrakHoundApiController
{
    [ApiGet(Description = "Returns a greeting with the time. Use it to check that the Api is running.")]
    [ApiResponse(200, typeof(string), Description = "The greeting")]
    public Task<TrakHoundApiResponse> Get(
        [FromQuery(Description = "Who to greet")] string name
        )
    {
        return Task.FromResult(Ok("UserPackageId : Get : " + System.DateTime.Now.ToString("o") + " : " + name));
    }

    [ApiGet("{name}", Description = "Returns a greeting with the time, for a name in the route.")]
    [ApiResponse(200, typeof(string), Description = "The greeting")]
    public Task<TrakHoundApiResponse> GetWithRouteParameter(
        [FromRoute(Description = "Who to greet")] string name
        )
    {
        return Task.FromResult(Ok("UserPackageId : GetWithRouteParameter : " + System.DateTime.Now.ToString("o") + " : " + name));
    }
}
using System.Text.Json;
using MyGym.Core;

namespace MyGym.Api;

internal static class ApiProblems
{
    internal static IResult Result(GymException error, string correlationId) => Results.Json(new
    {
        code = JsonNamingPolicy.CamelCase.ConvertName(error.Code.ToString()),
        messageKey = error.MessageKey,
        correlationId
    }, statusCode: error.Code switch
    {
        ErrorCode.Validation => StatusCodes.Status400BadRequest,
        ErrorCode.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorCode.Forbidden or ErrorCode.Revoked => StatusCodes.Status403Forbidden,
        ErrorCode.NotFound => StatusCodes.Status404NotFound,
        ErrorCode.Conflict or ErrorCode.CapacityChanged => StatusCodes.Status409Conflict,
        ErrorCode.RateLimited => StatusCodes.Status429TooManyRequests,
        ErrorCode.NotConfigured => StatusCodes.Status501NotImplemented,
        ErrorCode.OperationPending => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status500InternalServerError
    });
}

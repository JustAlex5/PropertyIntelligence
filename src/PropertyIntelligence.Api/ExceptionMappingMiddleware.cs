using System.Net;
using System.Text.Json;
using PropertyIntelligence.Api.Contracts;
using PropertyIntelligence.Application;

namespace PropertyIntelligence.Api;

public sealed class ExceptionMappingMiddleware(RequestDelegate next, ILogger<ExceptionMappingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            var (status, code, message) = ex switch
            {
                ArgumentException => (HttpStatusCode.BadRequest, "InvalidRequest", ex.Message),
                NotFoundException n => (HttpStatusCode.NotFound, n.Code, n.Message),
                ForbiddenException f => (HttpStatusCode.Forbidden, f.Code, f.Message),
                ConflictException c => (HttpStatusCode.Conflict, c.Code, c.Message),
                UnprocessableException u => (HttpStatusCode.UnprocessableEntity, u.Code, u.Message),
                _ => (HttpStatusCode.InternalServerError, "UnexpectedError", "An unexpected error occurred.")
            };

            if (status == HttpStatusCode.InternalServerError)
            {
                logger.LogError(ex, "Unhandled exception");
            }

            context.Response.StatusCode = (int)status;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(new ErrorResponse
            {
                Error = new ErrorBody { Code = code, Message = message }
            }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        }
    }
}

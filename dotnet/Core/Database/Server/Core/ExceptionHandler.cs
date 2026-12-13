// <copyright file="ExceptionHandler.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Server
{
    using System;
    using System.Net;
    using System.Text.Json;
    using System.Threading.Tasks;
    using Allors.Database.Protocol.Json;
    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Diagnostics;
    using Microsoft.AspNetCore.Hosting;
    using Microsoft.AspNetCore.Http;
    using NLog;
    using Microsoft.IdentityModel.Tokens;

    public static class ExceptionHandler
    {
        public static IApplicationBuilder ConfigureExceptionHandler(this IApplicationBuilder appBuilder, IHostingEnvironment env)
        {
            async Task Middleware(HttpContext context, Func<Task> next)
            {
                var exceptionHandler = context.Features.Get<IExceptionHandlerFeature>();
                if (exceptionHandler != null)
                {
                    var error = exceptionHandler.Error;

                    var logger = LogManager.GetCurrentClassLogger();
                    logger.Error(error, "Unhandled Exception");

                    context.Response.ContentType = "application/json";
                    context.Response.StatusCode = StatusCode(error);

                    var message = ErrorMessage(error, env.IsDevelopment());
                    await context.Response.WriteAsync(JsonSerializer.Serialize(message));
                }
                else
                {
                    await next();
                }
            }

            return appBuilder.UseExceptionHandler(v => v.Use(Middleware));
        }

        public static int StatusCode(Exception error) => error switch
        {
            InvalidRequestException => (int)HttpStatusCode.BadRequest,
            SecurityTokenExpiredException => (int)HttpStatusCode.Unauthorized,
            _ => (int)HttpStatusCode.InternalServerError,
        };

        public static string ErrorMessage(Exception error, bool isDevelopment)
        {
            if (isDevelopment)
            {
                return $"{error.Message}\n{error.StackTrace}";
            }

            // Production: never expose the raw exception detail (it is logged server-side above). The message of a refused
            // request depends only on the request and the model.
            return error switch
            {
                InvalidRequestException => error.Message,
                SecurityTokenExpiredException => "Authentication token expired.",
                _ => "An internal server error has occurred.",
            };
        }
    }
}

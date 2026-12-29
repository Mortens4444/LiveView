using Database.Services;
using LiveView.Core.Dependencies;
using LiveView.Core.Services;
using LiveView.Core.Services.MotionRecording;
using LiveView.Core.Services.Net;
using LiveView.WebApi.Authorization;
using LiveView.WebApi.Controllers;
using LiveView.WebApi.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using Mtf.Web.Interfaces;
using System.Text;
using System.Threading.RateLimiting;

namespace LiveView.WebApi
{
    public class Startup
    {
        public void ConfigureServices(IServiceCollection services)
        {
            ServiceProviderFactoryHelper.RegisterRepositories(services);
            ConverterServiceProviderFactoryHelper.RegisterConverters(services);

            services.AddScoped<PermissionSetterDependencies>();
            services.AddScoped<PermissionSetter>();
            services.AddScoped<CurrentUserPermissions>();
            services.AddSingleton(new LiveCameraStream(RecorderLocator.Default.GetStreamSource, CameraStreamPassword.Get));

            var jwtSigningKeyValue = AppConfig.GetString("JwtSigningKey");
            if (string.IsNullOrWhiteSpace(jwtSigningKeyValue) || Encoding.UTF8.GetBytes(jwtSigningKeyValue).Length < 32)
            {
                throw new InvalidOperationException(
                    "The JwtSigningKey environment variable must be set to a value of at least 32 bytes (256 bits) before LiveView.WebApi can start.");
            }

            var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSigningKeyValue));
            services.AddSingleton(new JwtOptions(signingKey));

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = JwtOptions.Issuer,
                        ValidateAudience = true,
                        ValidAudience = JwtOptions.Audience,
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = signingKey,
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.FromMinutes(1)
                    };
                });

            services.AddAuthorization(options =>
            {
                options.FallbackPolicy = new AuthorizationPolicyBuilder()
                    .RequireAuthenticatedUser()
                    .Build();
            });

            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                // The login is reachable from the phones of the whole network: a password must not be guessed by trying.
                options.AddPolicy(AuthController.LoginRateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? String.Empty,
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
            });

            services.AddControllers(options =>
            {
                options.Filters.Add<PermissionAuthorizationFilter>();
            }).ConfigureApplicationPartManager(manager =>
            {
                // Mtf.Web has no controllers, only base classes made for an older Mtf.Database (IRepository<TModel>, it does not exist any more):
                // searching it for controllers fails with a ReflectionTypeLoadException, and the application would not start.
                foreach (var part in manager.ApplicationParts.Where(part => part.Name == typeof(IConverter<,>).Assembly.GetName().Name).ToList())
                {
                    manager.ApplicationParts.Remove(part);
                }
            });
            // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
            services.AddOpenApi();
            services.AddEndpointsApiExplorer();
            services.AddSwaggerGen();
        }

        public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
        {
            // Before the static files: the login page of the phones must not be opened (and the password sent) without encryption when there is an HTTPS port.
            app.UseHttpsRedirection();
            app.UseDefaultFiles();
            app.UseStaticFiles(new StaticFileOptions
            {
                // Checked at every load (304 when it is the same): a phone must not go on with the scripts of an older version.
                OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache"
            });
            app.UseRouting();
            app.UseRateLimiter();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseSwagger();
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/openapi/v1.json", "LiveView.WebApi v1");
                options.RoutePrefix = "api-docs";
            });

            app.UseEndpoints(endpoints =>
            {
                endpoints.MapControllers();

                endpoints.MapGet("/", HtmlPageBuilder.RootHtmlPage);
                endpoints.MapGet("/{resource}.html", async (HttpContext ctx, string resource) =>
                {
                    await HtmlPageBuilder.ResourceHtmlPage(ctx, resource);
                });
            });
        }
    }
}

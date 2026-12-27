using Database.Services;
using LiveView.Core.Services;
using LiveView.WebApi.Services;

namespace LiveView.WebApi
{
    public class Program
    {
        public static void Main(string[] args)
        {
            if (IsStartedByLiveView)
            {
                DatabaseInitializer.InitializeWithConnectionString(LiveViewConnectionString!);
            }
            else if (!DatabaseInitializer.Initialize("LiveViewConnectionString"))
            {
                return;
            }
            CreateHostBuilder(args).Build().Run();
        }

        /// <summary>Set when LiveView starts the web server (see <see cref="WebServer"/>).</summary>
        private static string? LiveViewConnectionString => Environment.GetEnvironmentVariable(WebServer.ConnectionStringVariable);

        private static bool IsStartedByLiveView => !String.IsNullOrEmpty(LiveViewConnectionString);

        public static IHostBuilder CreateHostBuilder(string[] args) =>
            Host.CreateDefaultBuilder(args).ConfigureWebHostDefaults(webBuilder =>
            {
                webBuilder.UseStartup<Startup>();
                if (IsStartedByLiveView)
                {
                    webBuilder.ConfigureKestrel(options => options.ConfigureHttpsDefaults(https => https.ServerCertificate = WebServerCertificate.GetOrCreate()));
                }
            });

        public static WebApplication CreateWebApplication(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi();
            }

            return app;
        }
    }
}
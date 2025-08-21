using API.FurnitureStore.API.Configurations;
using API.FurnitureStore.API.Services;
using API.FurnitureStore.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using NLog;
using NLog.Web;

var logger = LogManager.Setup()
    .LoadConfigurationFromAppSettings()
    .GetCurrentClassLogger();

logger.Debug("init main");

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Add services to the container.

    builder.Services.AddControllers();
    // Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(c =>
    {
        c.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo { Title = "Furniture_Store_API", Version = "v1" });
        c.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
        {
            In = Microsoft.OpenApi.Models.ParameterLocation.Header,
            Description = "Please enter a valid token",
            Name = "Authorization",
            Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
            BearerFormat = "JWT",
            Scheme = "Bearer"
        });
        c.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
    {
        {
            new Microsoft.OpenApi.Models.OpenApiSecurityScheme
            {
                Reference = new Microsoft.OpenApi.Models.OpenApiReference
                {
                    Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            new string[] {}
        }
    });
    });

    builder.Services.AddDbContext<APIFurnitureStoreContext>(options =>
        options.UseSqlite(builder.Configuration.GetConnectionString("APIFurnitureStoreContext"))
    );

    builder.Services.Configure<JwtConfig>(builder.Configuration.GetSection("JwtConfig"));

    /*Email*/
    builder.Services.Configure<SmtpSettings>(builder.Configuration.GetSection("SmtpSettings"));
    builder.Services.AddSingleton<IEmailSender, EmailService>();

    var key = System.Text.Encoding.ASCII.GetBytes(builder.Configuration.GetSection("JwtConfig:Secret").Value);
    var tokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
    {
        ValidateIssuerSigningKey = true, //Siempre validar la clave de firma
        IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(key), //Clave de firma simétrica
        ValidateIssuer = false, //Para simplificar, no validar el emisor
        ValidateAudience = false, //Para simplificar, no validar la audiencia
        RequireExpirationTime = false,
        ValidateLifetime = true, //Validar la fecha de expiración del token
    };

    builder.Services.AddAuthentication(options =>
    {
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
    })
        .AddJwtBearer(jwt => {
            jwt.SaveToken = true;
            jwt.TokenValidationParameters = tokenValidationParameters;
        });

    builder.Services.AddDefaultIdentity<IdentityUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false; //Para simplificar, no requerir confirmación de cuenta
        options.Password.RequireDigit = true; //Para simplificar, requerir dígitos en la contraseña
        options.Password.RequireLowercase = true; //Para simplificar, requerir minúsculas en la contraseña
        options.Password.RequireUppercase = true; //Para simplificar, requerir mayúsculas en la contraseña
        options.Password.RequiredLength = 6; //Longitud mínima de la contraseña
    })
        .AddEntityFrameworkStores<APIFurnitureStoreContext>();

    builder.Services.AddSingleton(tokenValidationParameters);

    /*NLog*/
    builder.Logging.ClearProviders();
    builder.Host.UseNLog(); // NLog: Setup NLog for Dependency injection

    var app = builder.Build();

    // Configure the HTTP request pipeline.
    //if (app.Environment.IsDevelopment())
    //{
        app.UseSwagger();
        app.UseSwaggerUI();
    //}

    app.UseHttpsRedirection();

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();

    app.Run();

    //using (var scope = app.Services.CreateScope())
    //{
    //    var db = scope.ServiceProvider.GetRequiredService<APIFurnitureStoreContext>();
    //    db.Database.Migrate();
    //}
}
catch (Exception e)
{
    logger.Error(e, "An error occurred while starting the application.");
    throw;
}
finally
{
    LogManager.Shutdown(); // Ensure to flush and stop internal timers/threads before application exit
}



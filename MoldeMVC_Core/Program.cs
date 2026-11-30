using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MoldeMVC_Core.Data;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MoldeMVC_Core.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.MicrosoftAccount;
using MoldeMVC_Core.Roles;
using MoldeMVC_Core.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

// MongoDB: datos de la aerolinea
builder.Services.Configure<MongoDbSettings>(
    builder.Configuration.GetSection("MongoDb"));

builder.Services.AddSingleton<IMongoClient>(sp =>
{
    var settings = sp.GetRequiredService<IOptions<MongoDbSettings>>().Value;
    return new MongoClient(settings.ConnectionString);
});

builder.Services.AddSingleton(sp =>
{
    var settings = sp.GetRequiredService<IOptions<MongoDbSettings>>().Value;
    var client = sp.GetRequiredService<IMongoClient>();
    return client.GetDatabase(settings.DatabaseName);
});

builder.Services.AddSingleton<AerolineaMongoContext>();

//******************** Reglas de negocio (servicios de dominio) ********************
// Parametros de las politicas DP (reemplazan a la tabla ParametroPolitica de SQL)
builder.Services.Configure<PoliticasOptions>(builder.Configuration.GetSection("Politicas"));
// Singletons: guardan los candados asincronos (asientos por vuelo y secuencias idSql)
builder.Services.AddSingleton<CandadoVueloService>();
builder.Services.AddSingleton<SecuenciaService>();
builder.Services.AddSingleton<IRelojOperacion, RelojOperacion>();
builder.Services.AddSingleton<IAuditoriaService, AuditoriaLogService>();
// Servicios por peticion
builder.Services.AddScoped<DisponibilidadService>();
builder.Services.AddScoped<ItinerarioService>();
builder.Services.AddScoped<PasajeroService>();
builder.Services.AddScoped<ComprobanteService>();
builder.Services.AddScoped<ReservaService>();
builder.Services.AddScoped<PagoService>();
builder.Services.AddScoped<CancelacionService>();
builder.Services.AddScoped<CheckInService>();
builder.Services.AddScoped<VueloService>();
builder.Services.AddScoped<BusquedaService>();
builder.Services.AddScoped<ConsultaReservasService>();
//*********************************************************************************

//builder.Services.AddDefaultIdentity<IdentityUser>(options => options.SignIn.RequireConfirmedAccount = true)
//    .AddEntityFrameworkStores<ApplicationDbContext>();
builder.Services.AddControllersWithViews();

//******************** Politica de acceso administrativo ********************
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("SoloAdministrativos", policy =>
        policy.RequireRole(NombresRol.SuperAdmin, NombresRol.Administrador));
    options.AddPolicy("SoloSuperAdmin", policy =>
        policy.RequireRole(NombresRol.SuperAdmin));
});
//*****************************************************************************

/*
    Se agrega el servicio de autenticación al proyecto.
    Esto permite que la aplicación pueda iniciar sesión usando
    proveedores externos, en este caso Microsoft.
*/
/*
    El secreto NO se guarda en appsettings.json (el repositorio es publico).
    Se lee de User Secrets: dotnet user-secrets set "MicrosoftSecretId" "<valor>"
    Si no esta configurado, la aplicacion arranca igual pero sin el boton de Microsoft.
*/
var microsoftConfigurado =
    !string.IsNullOrWhiteSpace(builder.Configuration["MicrosoftClientId"]) &&
    !string.IsNullOrWhiteSpace(builder.Configuration["MicrosoftSecretId"]);

var autenticacion = builder.Services.AddAuthentication();

if (microsoftConfigurado)
    autenticacion

    /*
        Se configura Microsoft como proveedor externo de autenticación.
        Esto permitirá que el usuario pueda iniciar sesión con una cuenta Microsoft.
    */
    .AddMicrosoftAccount(opciones =>
    {
        /*
            Se obtiene el ID de cliente desde el archivo appsettings.json.
            Este valor corresponde al "Id. de aplicación cliente"
            copiado desde Microsoft Entra ID.
        */
        opciones.ClientId = builder.Configuration["MicrosoftClientId"]!;

        /*
            Se obtiene el secreto del cliente desde User Secrets (no desde appsettings.json).
            Este valor corresponde al "Valor" del secreto creado en Azure.
            No se debe colocar el Id. de secreto.
        */
        opciones.ClientSecret = builder.Configuration["MicrosoftSecretId"]!;
    });

/*
    Se configuran opciones adicionales para la cookie de autenticación.
    Identity usa cookies para mantener la sesión iniciada del usuario.
*/
builder.Services.PostConfigure<CookieAuthenticationOptions>(
    IdentityConstants.ApplicationScheme,
    opciones =>
    {

        opciones.LoginPath = "/Identity/Account/Login";
        opciones.AccessDeniedPath = "/Identity/Account/AccessDenied";
    });

//******************** Configurar la autenticación *********************************
builder.Services.AddDefaultIdentity<IdentityUser>(options =>
{
    // Desactivar los requisitos de la contraseña
    options.Password.RequireDigit = false; // No requiere dígitos
    options.Password.RequireLowercase = false; // No requiere minúsculas
    options.Password.RequireUppercase = false; // No requiere mayúsculas
    options.Password.RequireNonAlphanumeric = false; // No requiere caracteres especiales
    options.Password.RequiredLength = 3; // Longitud mínima de 3 caracteres

    // No requerimos la confirmación de cuenta para iniciar sesión
    options.SignIn.RequireConfirmedAccount = false;

    // Configuramos la validación de correo
    options.User.RequireUniqueEmail = false;
})
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>();
//*******************************************************************************

// Para que el cambio de rol se refleje sin cerrar sesión
builder.Services.Configure<SecurityStampValidatorOptions>(o =>
    o.ValidationInterval = TimeSpan.FromMinutes(1));
//*******************************************************************************

builder.Services.AddScoped<ServicioPermisos>();

var app = builder.Build();

//************** Aplicar Migraciones Automáticamente **********************
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;

    try
    {
        // Primero se crean las tablas de Identity; despues los roles y usuarios iniciales (RT-09: asincrono)
        var context = services.GetRequiredService<ApplicationDbContext>();
        await context.Database.MigrateAsync(); // Aplica las migraciones pendientes
    }
    catch (Exception ex)
    {
        // Registra errores en el log en caso de que falle
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while migrating the database.");
    }

    // Roles, permisos y usuarios iniciales (superusuario, administrador y counter) creados por codigo
    await RolesUsuarios.InitializeRoles(services);
}
//***********************************************************************


// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
/*
    Habilita la autenticación.
    Aquí la aplicación verifica si el usuario ha iniciado sesión.
*/
app.UseAuthentication();

/*
    Habilita la autorización.
    Después de autenticar al usuario, verifica si tiene permisos
    para acceder a una página o recurso específico.
*/
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

app.Run();

using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using MoldeMVC_Core.Areas.Identity.Pages.Account;
using MoldeMVC_Core.Controllers;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Roles;

namespace AerolineaVIP.Pruebas.Funcionales
{
    // ================================================================================
    //  MOD-01 Identidad y seguridad: CP-001 a CP-004
    //  Usa ASP.NET Core Identity con una base EF Core EN MEMORIA (no toca SQL Server)
    //  y el mismo inicializador de roles/usuarios del sistema (RolesUsuarios.InitializeRoles).
    // ================================================================================
    public class CP01_IdentidadTests
    {
        // Configuracion equivalente a Program.cs (AddDefaultIdentity + AddRoles + politicas)
        private static async Task<ServiceProvider> CrearIdentidadAsync()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            var nombreBd = "Identidad_" + Guid.NewGuid();   // una base en memoria por prueba
            services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(nombreBd));
            services.AddAuthentication();
            services.AddIdentityCore<IdentityUser>(options =>
                {
                    options.Password.RequireDigit = false;
                    options.Password.RequireLowercase = false;
                    options.Password.RequireUppercase = false;
                    options.Password.RequireNonAlphanumeric = false;
                    options.Password.RequiredLength = 3;
                    options.SignIn.RequireConfirmedAccount = false;
                    options.Lockout.MaxFailedAccessAttempts = 5;
                })
                .AddRoles<IdentityRole>()
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddSignInManager();
            services.AddAuthorization(options =>
            {
                options.AddPolicy("SoloAdministrativos", p => p.RequireRole(NombresRol.SuperAdmin, NombresRol.Administrador));
                options.AddPolicy("SoloSuperAdmin", p => p.RequireRole(NombresRol.SuperAdmin));
            });

            var proveedor = services.BuildServiceProvider();
            await RolesUsuarios.InitializeRoles(proveedor.CreateScope().ServiceProvider);
            return proveedor;
        }

        [Fact(DisplayName = "CP-001 Registro válido: se crea la cuenta con el rol público Pasajero")]
        public async Task CP001_RegistroValido()
        {
            await using var sp = await CrearIdentidadAsync();
            var userManager = sp.GetRequiredService<UserManager<IdentityUser>>();

            // Politica de contrasenas del registro (ValidacionesCuenta) sin errores
            var modelState = new ModelStateDictionary();
            ValidacionesCuenta.ValidarUsuario(modelState, "UserName", "maria.prueba");
            ValidacionesCuenta.ValidarPassword(modelState, "Password", "ClaveSegura2026", "maria.prueba", "maria@prueba.ec");
            Assert.True(modelState.IsValid);

            var usuario = new IdentityUser { UserName = "maria.prueba", Email = "maria@prueba.ec" };
            var alta = await userManager.CreateAsync(usuario, "ClaveSegura2026");
            var rol = await userManager.AddToRoleAsync(usuario, NombresRol.Publicos.Single());

            Assert.True(alta.Succeeded);
            Assert.True(rol.Succeeded);
            Assert.True(await userManager.IsInRoleAsync(usuario, NombresRol.Pasajero));
        }

        [Fact(DisplayName = "CP-001 Registro: los roles se crean por código y el registro público no ofrece roles elevados")]
        public async Task CP001_RolesPorCodigoYRegistroSinRolesElevados()
        {
            await using var sp = await CrearIdentidadAsync();
            var roleManager = sp.GetRequiredService<RoleManager<IdentityRole>>();

            foreach (var rol in NombresRol.Todos)
                Assert.True(await roleManager.RoleExistsAsync(rol), $"Falta el rol {rol}");

            Assert.Equal(new[] { NombresRol.Pasajero }, NombresRol.Publicos);
            Assert.DoesNotContain(NombresRol.SuperAdmin, NombresRol.Publicos);
            Assert.DoesNotContain(NombresRol.Administrador, NombresRol.Publicos);
            Assert.DoesNotContain(NombresRol.Counter, NombresRol.Publicos);
        }

        [Fact(DisplayName = "CP-001 Registro: una contraseña débil se rechaza en el servidor")]
        public void CP001_PasswordDebilSeRechaza()
        {
            var modelState = new ModelStateDictionary();
            ValidacionesCuenta.ValidarPassword(modelState, "Password", "abc", "maria.prueba", "maria@prueba.ec");
            Assert.False(modelState.IsValid);
        }

        [Theory(DisplayName = "CP-002 Inicio de sesión válido con los usuarios semilla")]
        [InlineData("SuperAdmin", "superadmin123", "SuperAdmin")]
        [InlineData("Administrador", "admin123", "Administrador")]
        [InlineData("Counter", "counter123", "Counter")]
        public async Task CP002_InicioSesionValido(string usuario, string clave, string rolEsperado)
        {
            await using var sp = await CrearIdentidadAsync();
            var userManager = sp.GetRequiredService<UserManager<IdentityUser>>();
            var signIn = sp.GetRequiredService<SignInManager<IdentityUser>>();

            var user = await userManager.FindByNameAsync(usuario);
            Assert.NotNull(user);

            var resultado = await signIn.CheckPasswordSignInAsync(user!, clave, lockoutOnFailure: true);

            Assert.True(resultado.Succeeded);
            Assert.True(await userManager.IsInRoleAsync(user!, rolEsperado));
        }

        [Fact(DisplayName = "CP-003 Credenciales incorrectas: el acceso se niega y se cuenta el intento fallido")]
        public async Task CP003_CredencialesIncorrectas()
        {
            await using var sp = await CrearIdentidadAsync();
            var userManager = sp.GetRequiredService<UserManager<IdentityUser>>();
            var signIn = sp.GetRequiredService<SignInManager<IdentityUser>>();
            var user = (await userManager.FindByNameAsync("Administrador"))!;

            var resultado = await signIn.CheckPasswordSignInAsync(user, "clave-incorrecta", lockoutOnFailure: true);

            Assert.False(resultado.Succeeded);
            Assert.Equal(1, await userManager.GetAccessFailedCountAsync(user));
            Assert.Null(await userManager.FindByNameAsync("usuario-que-no-existe"));
        }

        [Fact(DisplayName = "CP-004 Acceso administrativo indebido: un Pasajero o Counter no cumple las políticas administrativas")]
        public async Task CP004_AccesoAdministrativoIndebido()
        {
            await using var sp = await CrearIdentidadAsync();
            var autorizacion = sp.GetRequiredService<IAuthorizationService>();

            ClaimsPrincipal ConRol(string rol) => new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Role, rol) }, "Pruebas"));

            Assert.False((await autorizacion.AuthorizeAsync(ConRol(NombresRol.Pasajero), "SoloAdministrativos")).Succeeded);
            Assert.False((await autorizacion.AuthorizeAsync(ConRol(NombresRol.Counter), "SoloAdministrativos")).Succeeded);
            Assert.False((await autorizacion.AuthorizeAsync(ConRol(NombresRol.Administrador), "SoloSuperAdmin")).Succeeded);
            Assert.True((await autorizacion.AuthorizeAsync(ConRol(NombresRol.Administrador), "SoloAdministrativos")).Succeeded);
            Assert.True((await autorizacion.AuthorizeAsync(ConRol(NombresRol.SuperAdmin), "SoloSuperAdmin")).Succeeded);
        }

        [Theory(DisplayName = "CP-004 Los controladores administrativos exigen la política correcta")]
        [InlineData(typeof(AdminController), "SoloAdministrativos")]
        [InlineData(typeof(AeronavesController), "SoloAdministrativos")]
        [InlineData(typeof(VuelosController), "SoloAdministrativos")]
        [InlineData(typeof(RutasController), "SoloAdministrativos")]
        [InlineData(typeof(global::AerolineaVIP.Controllers.UsuariosController), "SoloAdministrativos")]
        [InlineData(typeof(ReportesController), "SoloAdministrativos")]
        [InlineData(typeof(RolesController), "SoloSuperAdmin")]
        [InlineData(typeof(PermisosController), "SoloSuperAdmin")]
        public void CP004_ControladoresProtegidos(Type controlador, string politica)
        {
            var atributo = controlador.GetCustomAttribute<AuthorizeAttribute>();
            Assert.NotNull(atributo);
            Assert.Equal(politica, atributo!.Policy);
        }
    }
}

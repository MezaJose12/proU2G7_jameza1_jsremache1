// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
#nullable disable

using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using MoldeMVC_Core.Roles;

namespace MoldeMVC_Core.Areas.Identity.Pages.Account
{
    // Pantalla 3 - Registro de usuarios (RF-001).
    // Seguridad del registro: el formulario permite seleccionar el rol, pero solo ofrece los
    // roles publicos (NombresRol.Publicos = Pasajero). El servidor vuelve a validar el rol
    // recibido: un rol elevado enviado a mano (Administrador, SuperAdmin, Counter) se rechaza.
    public class RegisterModel : PageModel
    {
        private readonly SignInManager<IdentityUser> _signInManager;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly IUserStore<IdentityUser> _userStore;
        private readonly IUserEmailStore<IdentityUser> _emailStore;
        private readonly ILogger<RegisterModel> _logger;
        private readonly IEmailSender _emailSender;

        public RegisterModel(
            UserManager<IdentityUser> userManager,
            IUserStore<IdentityUser> userStore,
            SignInManager<IdentityUser> signInManager,
            ILogger<RegisterModel> logger,
            IEmailSender emailSender)
        {
            _userManager = userManager;
            _userStore = userStore;
            _emailStore = GetEmailStore();
            _signInManager = signInManager;
            _logger = logger;
            _emailSender = emailSender;
        }

        [BindProperty]
        public InputModel Input { get; set; }

        public string ReturnUrl { get; set; }

        // Roles que un visitante puede elegir al registrarse (nunca roles elevados)
        public List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> RolesDisponibles { get; } =
            NombresRol.Publicos.Select(r => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(r, r)).ToList();

        public IList<AuthenticationScheme> ExternalLogins { get; set; }

        // Los nombres y apellidos se guardan como claims del usuario (AspNetUserClaims),
        // asi no se modifica el esquema de AspNetUsers.
        public class InputModel
        {
            [Required(ErrorMessage = "Ingrese sus nombres.")]
            [StringLength(60, MinimumLength = 2, ErrorMessage = "Los nombres deben tener entre 2 y 60 caracteres.")]
            [Display(Name = "Nombres")]
            public string Nombres { get; set; }

            [Required(ErrorMessage = "Ingrese sus apellidos.")]
            [StringLength(60, MinimumLength = 2, ErrorMessage = "Los apellidos deben tener entre 2 y 60 caracteres.")]
            [Display(Name = "Apellidos")]
            public string Apellidos { get; set; }

            [Required(ErrorMessage = "Ingrese un nombre de usuario.")]
            [StringLength(30, MinimumLength = 3, ErrorMessage = "El usuario debe tener entre 3 y 30 caracteres.")]
            [RegularExpression(@"^[a-zA-Z0-9._-]+$", ErrorMessage = "Use solo letras, números, punto, guion o guion bajo, sin espacios.")]
            [Display(Name = "Usuario")]
            public string UserName { get; set; }

            [Required(ErrorMessage = "Ingrese su correo electrónico.")]
            [EmailAddress(ErrorMessage = "Ingrese un correo electrónico válido.")]
            [StringLength(100, ErrorMessage = "El correo no puede superar 100 caracteres.")]
            [Display(Name = "Correo electrónico")]
            public string Email { get; set; }

            [Required(ErrorMessage = "Ingrese una contraseña.")]
            [StringLength(100, MinimumLength = ValidacionesCuenta.LongitudMinimaPassword, ErrorMessage = "La contraseña debe tener entre {2} y {1} caracteres.")]
            [DataType(DataType.Password)]
            [Display(Name = "Contraseña")]
            public string Password { get; set; }

            [Required(ErrorMessage = "Confirme la contraseña.")]
            [DataType(DataType.Password)]
            [Display(Name = "Confirmar contraseña")]
            [Compare("Password", ErrorMessage = "La contraseña y su confirmación no coinciden.")]
            public string ConfirmPassword { get; set; }

            [Required(ErrorMessage = "Seleccione el tipo de cuenta.")]
            [Display(Name = "Rol")]
            public string Rol { get; set; }
        }

        public async Task<IActionResult> OnGetAsync(string returnUrl = null)
        {
            // Un usuario con sesion iniciada no necesita registrarse
            if (User.Identity?.IsAuthenticated == true) return LocalRedirect(Url.Content("~/"));

            ReturnUrl = returnUrl;
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(string returnUrl = null)
        {
            returnUrl ??= Url.Content("~/");
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();

            // ---------- Validaciones de servidor (no dependen del navegador) ----------
            Input.Nombres = ValidacionesCuenta.Limpiar(Input.Nombres);
            Input.Apellidos = ValidacionesCuenta.Limpiar(Input.Apellidos);
            Input.UserName = (Input.UserName ?? "").Trim();
            Input.Email = (Input.Email ?? "").Trim().ToLowerInvariant();

            ValidacionesCuenta.ValidarNombre(ModelState, "Input.Nombres", Input.Nombres, "Nombres");
            ValidacionesCuenta.ValidarNombre(ModelState, "Input.Apellidos", Input.Apellidos, "Apellidos");
            ValidacionesCuenta.ValidarUsuario(ModelState, "Input.UserName", Input.UserName);
            ValidacionesCuenta.ValidarPassword(ModelState, "Input.Password", Input.Password, Input.UserName, Input.Email);

            // El rol se valida en el servidor: solo se aceptan los roles publicos
            if (!string.IsNullOrEmpty(Input.Rol) && !NombresRol.Publicos.Contains(Input.Rol))
            {
                _logger.LogWarning("AUDITORIA | usuario={Usuario} | operacion=Registro | resultado=RolNoPermitido({Rol})", Input.UserName, Input.Rol);
                ModelState.AddModelError("Input.Rol", "El rol seleccionado no está disponible para el registro público.");
            }

            if (!string.IsNullOrEmpty(Input.UserName) && await _userManager.FindByNameAsync(Input.UserName) != null)
                ModelState.AddModelError("Input.UserName", "Ese nombre de usuario ya está en uso.");
            await ValidacionesCuenta.ValidarCorreoUnicoAsync(_userManager, ModelState, "Input.Email", Input.Email);

            if (!ModelState.IsValid)
            {
                return Page();
            }

            // ---------- Alta de la cuenta ----------
            var user = CreateUser();
            await _userStore.SetUserNameAsync(user, Input.UserName, CancellationToken.None);
            await _emailStore.SetEmailAsync(user, Input.Email, CancellationToken.None);
            var result = await _userManager.CreateAsync(user, Input.Password);

            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError(string.Empty, ValidacionesCuenta.Traducir(error));
                return Page();
            }

            // Rol ya validado: solo un rol publico (Pasajero); nunca Administrador ni SuperAdmin
            var addRole = await _userManager.AddToRoleAsync(user, Input.Rol);
            var addClaims = await _userManager.AddClaimsAsync(user, new[]
            {
                new Claim(ClaimTypes.GivenName, Input.Nombres),
                new Claim(ClaimTypes.Surname, Input.Apellidos)
            });
            if (!addRole.Succeeded || !addClaims.Succeeded)
            {
                // No se dejan cuentas incompletas: se revierte el alta
                await _userManager.DeleteAsync(user);
                ModelState.AddModelError(string.Empty, "No se pudo completar el registro. Intente nuevamente.");
                return Page();
            }

            _logger.LogInformation("AUDITORIA | usuario={Usuario} | operacion=Registro | resultado=OK", Input.UserName);

            var userId = await _userManager.GetUserIdAsync(user);
            var code = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(code));
            var callbackUrl = Url.Page(
                "/Account/ConfirmEmail",
                pageHandler: null,
                values: new { area = "Identity", userId = userId, code = code, returnUrl = returnUrl },
                protocol: Request.Scheme);

            await _emailSender.SendEmailAsync(Input.Email, "Confirme su correo - Aerolínea VIP",
                $"Confirme su cuenta haciendo <a href='{HtmlEncoder.Default.Encode(callbackUrl)}'>clic aquí</a>.");

            if (_userManager.Options.SignIn.RequireConfirmedAccount)
            {
                return RedirectToPage("RegisterConfirmation", new { email = Input.Email, returnUrl = returnUrl });
            }

            await _signInManager.SignInAsync(user, isPersistent: false);
            return LocalRedirect(returnUrl);
        }

        private IdentityUser CreateUser()
        {
            try
            {
                return Activator.CreateInstance<IdentityUser>();
            }
            catch
            {
                throw new InvalidOperationException($"Can't create an instance of '{nameof(IdentityUser)}'.");
            }
        }

        private IUserEmailStore<IdentityUser> GetEmailStore()
        {
            if (!_userManager.SupportsUserEmail)
            {
                throw new NotSupportedException("The default UI requires a user store with email support.");
            }
            return (IUserEmailStore<IdentityUser>)_userStore;
        }
    }
}

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using MoldeMVC_Core.Roles;

namespace MoldeMVC_Core.Areas.Identity.Pages.Account
{
    public class LoginModel : PageModel
    {
        private readonly SignInManager<IdentityUser> _signInManager;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly ILogger<LoginModel> _logger;

        public LoginModel(SignInManager<IdentityUser> signInManager, UserManager<IdentityUser> userManager,ILogger<LoginModel> logger)
        {
            _signInManager = signInManager;
            _userManager = userManager;
            _logger = logger;
        }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        [BindProperty]
        public InputModel Input { get; set; }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        public IList<AuthenticationScheme> ExternalLogins { get; set; }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        public string ReturnUrl { get; set; }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        [TempData]
        public string ErrorMessage { get; set; }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        // Pantalla 2 - Inicio de sesion (RF-002): con usuario o correo y contrasena
        public class InputModel
        {
            [Required(ErrorMessage = "Ingrese su usuario o correo.")]
            [StringLength(100, ErrorMessage = "El usuario o correo no puede superar 100 caracteres.")]
            [Display(Name = "Usuario o correo")]
            public string UserName { get; set; }

            [Required(ErrorMessage = "Ingrese su contraseña.")]
            [StringLength(100, ErrorMessage = "La contraseña no puede superar 100 caracteres.")]
            [DataType(DataType.Password)]
            [Display(Name = "Contraseña")]
            public string Password { get; set; }

            [Display(Name = "Recordarme")]
            public bool RememberMe { get; set; }
        }

        public async Task<IActionResult> OnGetAsync(string returnUrl = null)
        {
            if (!string.IsNullOrEmpty(ErrorMessage))
            {
                ModelState.AddModelError(string.Empty, ErrorMessage);
            }

            returnUrl ??= Url.Content("~/");

            // Si ya hay sesion iniciada, se envia al area que le corresponde
            if (User.Identity?.IsAuthenticated == true)
            {
                return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/"));
            }

            // Clear the existing external cookie to ensure a clean login process
            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);

            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
            ReturnUrl = returnUrl;
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(string returnUrl = null)
        {
            returnUrl ??= Url.Content("~/");
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();

            // ---------- Validaciones de servidor ----------
            Input.UserName = (Input.UserName ?? "").Trim();
            if (Input.UserName.Any(char.IsWhiteSpace))
                ModelState.AddModelError("Input.UserName", "El usuario o correo no puede contener espacios.");

            if (!ModelState.IsValid)
            {
                return Page();
            }

            // Se acepta usuario o correo; el mensaje de error no revela cual de los dos fallo (RT-07)
            var user = await _userManager.FindByNameAsync(Input.UserName);
            if (user == null && Input.UserName.Contains('@'))
                user = await _userManager.FindByEmailAsync(Input.UserName);

            if (user == null)
            {
                _logger.LogWarning("AUDITORIA | usuario={Usuario} | operacion=Login | resultado=RECHAZADO", Input.UserName);
                ModelState.AddModelError(string.Empty, "Usuario o contraseña incorrectos.");
                Input.Password = null;
                return Page();
            }

            // lockoutOnFailure: true -> tras varios intentos fallidos la cuenta se bloquea temporalmente
            var result = await _signInManager.PasswordSignInAsync(user, Input.Password, Input.RememberMe, lockoutOnFailure: true);

            if (result.Succeeded)
            {
                _logger.LogInformation("AUDITORIA | usuario={Usuario} | operacion=Login | resultado=OK", user.UserName);

                // Si venia de una pagina protegida, returnUrl trae esa pagina y se respeta.
                // Si no, se envia segun el rol: administracion -> pantalla 17.
                if (returnUrl == Url.Content("~/") &&
                    (await _userManager.IsInRoleAsync(user, NombresRol.SuperAdmin) ||
                     await _userManager.IsInRoleAsync(user, NombresRol.Administrador)))
                {
                    return LocalRedirect("/Admin");
                }
                return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/"));
            }

            if (result.RequiresTwoFactor)
            {
                return RedirectToPage("./LoginWith2fa", new { ReturnUrl = returnUrl, RememberMe = Input.RememberMe });
            }

            if (result.IsLockedOut)
            {
                _logger.LogWarning("AUDITORIA | usuario={Usuario} | operacion=Login | resultado=BLOQUEADO", user.UserName);
                return RedirectToPage("./Lockout");
            }

            if (result.IsNotAllowed)
            {
                ModelState.AddModelError(string.Empty, "Debe confirmar su correo antes de iniciar sesión.");
                Input.Password = null;
                return Page();
            }

            _logger.LogWarning("AUDITORIA | usuario={Usuario} | operacion=Login | resultado=RECHAZADO", user.UserName);
            ModelState.AddModelError(string.Empty, "Usuario o contraseña incorrectos.");
            Input.Password = null;
            return Page();
        }
    }
}

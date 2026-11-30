using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace MoldeMVC_Core.Areas.Identity.Pages.Account
{
    // Reglas de validacion de cuentas que comparten las paginas de Areas/Identity/Pages/Account.
    // Cada .cshtml.cs las invoca en su OnPost (validacion de servidor, RF-051), ademas de las
    // DataAnnotations de su InputModel (validacion de cliente con jQuery Validation).
    public static class ValidacionesCuenta
    {
        public const int LongitudMinimaPassword = 8;

        private static readonly Regex UsuarioValido = new(@"^[a-zA-Z0-9._-]{3,30}$", RegexOptions.Compiled);
        private static readonly Regex NombreValido = new(@"^[\p{L}][\p{L} '\-]{1,59}$", RegexOptions.Compiled);
        private static readonly Regex TelefonoValido = new(@"^0\d{9}$", RegexOptions.Compiled);

        // Politica de contrasenas del proyecto (MOD-01: "fortaleza de credenciales segun politica").
        // Program.cs deja a Identity con requisitos minimos; la politica real se aplica aqui.
        public static void ValidarPassword(ModelStateDictionary modelState, string campo, string? password, string? usuario = null, string? correo = null)
        {
            if (string.IsNullOrEmpty(password)) return; // [Required] ya informa el campo vacio

            if (password.Length < LongitudMinimaPassword)
                modelState.AddModelError(campo, $"La contraseña debe tener al menos {LongitudMinimaPassword} caracteres.");
            if (!password.Any(char.IsUpper))
                modelState.AddModelError(campo, "La contraseña debe tener al menos una letra mayúscula.");
            if (!password.Any(char.IsLower))
                modelState.AddModelError(campo, "La contraseña debe tener al menos una letra minúscula.");
            if (!password.Any(char.IsDigit))
                modelState.AddModelError(campo, "La contraseña debe tener al menos un número.");
            if (password.Any(char.IsWhiteSpace))
                modelState.AddModelError(campo, "La contraseña no puede contener espacios.");
            if (!string.IsNullOrEmpty(usuario) && password.Contains(usuario, StringComparison.OrdinalIgnoreCase))
                modelState.AddModelError(campo, "La contraseña no puede contener el nombre de usuario.");
            if (!string.IsNullOrEmpty(correo) && correo.Contains('@') &&
                password.Contains(correo.Split('@')[0], StringComparison.OrdinalIgnoreCase))
                modelState.AddModelError(campo, "La contraseña no puede contener su correo.");
        }

        public static void ValidarUsuario(ModelStateDictionary modelState, string campo, string? usuario)
        {
            if (string.IsNullOrEmpty(usuario)) return;
            if (!UsuarioValido.IsMatch(usuario))
                modelState.AddModelError(campo, "El usuario debe tener entre 3 y 30 caracteres: letras, números, punto, guion o guion bajo, sin espacios.");
        }

        public static void ValidarNombre(ModelStateDictionary modelState, string campo, string? valor, string etiqueta)
        {
            if (string.IsNullOrEmpty(valor)) return;
            if (!NombreValido.IsMatch(valor))
                modelState.AddModelError(campo, $"{etiqueta} solo puede contener letras y espacios (2 a 60 caracteres).");
        }

        public static void ValidarTelefono(ModelStateDictionary modelState, string campo, string? telefono)
        {
            if (string.IsNullOrEmpty(telefono)) return;
            if (!TelefonoValido.IsMatch(telefono))
                modelState.AddModelError(campo, "El teléfono debe tener 10 dígitos y empezar con 0 (por ejemplo 0991234567).");
        }

        // Correo unico (Program.cs no lo exige para no cambiar la configuracion de Identity;
        // la regla se aplica aqui). excluirUsuarioId permite que el propio usuario conserve su correo.
        public static async Task ValidarCorreoUnicoAsync(UserManager<IdentityUser> userManager, ModelStateDictionary modelState,
            string campo, string? correo, string? excluirUsuarioId = null)
        {
            if (string.IsNullOrEmpty(correo)) return;
            var existente = await userManager.FindByEmailAsync(correo);
            if (existente != null && existente.Id != excluirUsuarioId)
                modelState.AddModelError(campo, "Ya existe una cuenta registrada con ese correo.");
        }

        // Traduce los errores de Identity mas comunes al espanol (RNF-010)
        public static string Traducir(IdentityError error) => error.Code switch
        {
            "DuplicateUserName" => "Ese nombre de usuario ya está en uso.",
            "DuplicateEmail" => "Ya existe una cuenta registrada con ese correo.",
            "InvalidUserName" => "El nombre de usuario contiene caracteres no permitidos.",
            "InvalidEmail" => "El correo no es válido.",
            "PasswordTooShort" => "La contraseña es demasiado corta.",
            "PasswordMismatch" => "La contraseña actual no es correcta.",
            "InvalidToken" => "El enlace ya no es válido o expiró. Solicite uno nuevo.",
            "UserAlreadyHasPassword" => "La cuenta ya tiene una contraseña.",
            "LoginAlreadyAssociated" => "Esa cuenta externa ya está vinculada a otro usuario.",
            _ => "No se pudo completar la operación. Revise los datos e intente nuevamente."
        };

        public static string Limpiar(string? valor) => Regex.Replace((valor ?? "").Trim(), @"\s+", " ");
    }
}

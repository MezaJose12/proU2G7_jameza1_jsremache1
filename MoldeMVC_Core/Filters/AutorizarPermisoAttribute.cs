//******************** Filtro de autorizacion por permiso ********************
using MoldeMVC_Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MoldeMVC_Core.Filters
{
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
    public class AutorizarPermisoAttribute : TypeFilterAttribute
    {
        public AutorizarPermisoAttribute(string modulo, string accion)
            : base(typeof(AutorizarPermisoFilter))
        {
            Arguments = new object[] { modulo, accion };
        }
    }

    public class AutorizarPermisoFilter : IAsyncAuthorizationFilter
    {
        private readonly string _modulo;
        private readonly string _accion;
        private readonly ServicioPermisos _servicio;

        public AutorizarPermisoFilter(string modulo, string accion, ServicioPermisos servicio)
        {
            _modulo = modulo; _accion = accion; _servicio = servicio;
        }

        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var usuario = context.HttpContext.User;
            if (usuario?.Identity?.IsAuthenticated != true)
            {
                context.Result = new ChallengeResult();
                return;
            }
            if (!await _servicio.TienePermisoAsync(usuario, _modulo, _accion))
                context.Result = new ForbidResult();
        }
    }
}
//*********************************************************************************


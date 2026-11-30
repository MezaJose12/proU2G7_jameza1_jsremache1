using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Controllers
{
    // Pantalla 21 - Consultas y reportes administrativos (RF-045 ocupacion, RF-046 actividad comercial).
    // Todo se calcula desde los documentos actuales; no se guardan totales (seccion 18.1 del enunciado).
    [Authorize(Policy = "SoloAdministrativos")]
    public class ReportesController : Controller
    {
        private readonly AerolineaMongoContext _db;
        private readonly DisponibilidadService _disponibilidad;
        private readonly IRelojOperacion _reloj;

        public ReportesController(AerolineaMongoContext db, DisponibilidadService disponibilidad, IRelojOperacion reloj)
        {
            _db = db;
            _disponibilidad = disponibilidad;
            _reloj = reloj;
        }

        public class FilaOcupacion
        {
            public Vuelo Vuelo { get; set; } = default!;
            public int Capacidad { get; set; }
            public int Confirmados { get; set; }
            public int Reservados { get; set; }
            public decimal Ingresos { get; set; }
            public int Porcentaje => Capacidad == 0 ? 0 : (int)Math.Round(100.0 * (Confirmados + Reservados) / Capacidad);
        }

        public class ReporteResultado
        {
            public DateTime Desde { get; set; }
            public DateTime Hasta { get; set; }
            public string? Ruta { get; set; }
            public List<string> Rutas { get; set; } = new();
            public List<FilaOcupacion> Ocupacion { get; set; } = new();
            public int Compras { get; set; }
            public int ComprasPagadas { get; set; }
            public int ComprasAnuladas { get; set; }
            public decimal ImportePagado { get; set; }
            public int PagosAprobados { get; set; }
            public int PagosRechazados { get; set; }
            public int PagosReversados { get; set; }
            public int ReservasCanceladas { get; set; }
            public int ReservasExpiradas { get; set; }
        }

        public async Task<IActionResult> Index(DateTime? desde, DateTime? hasta, string? ruta)
        {
            var hoy = _reloj.Ahora.Date;
            var m = new ReporteResultado
            {
                Desde = (desde ?? hoy.AddDays(-30)).Date,
                Hasta = (hasta ?? hoy.AddDays(30)).Date,
                Ruta = ruta
            };
            if (m.Hasta < m.Desde) (m.Desde, m.Hasta) = (m.Hasta, m.Desde);
            var d = DateTime.SpecifyKind(m.Desde, DateTimeKind.Utc);
            var h = DateTime.SpecifyKind(m.Hasta.AddDays(1), DateTimeKind.Utc);

            // ---------- Ocupacion por vuelo, fecha y ruta ----------
            var vuelos = await _db.Vuelos
                .Find(Builders<Vuelo>.Filter.Gte(v => v.fechaOperacion, d) & Builders<Vuelo>.Filter.Lt(v => v.fechaOperacion, h))
                .SortBy(v => v.fechaOperacion).ToListAsync();
            m.Rutas = vuelos.Select(v => v.RutaTexto).Distinct().OrderBy(x => x).ToList();
            if (!string.IsNullOrEmpty(ruta)) vuelos = vuelos.Where(v => v.RutaTexto == ruta).ToList();

            var ocupan = await _disponibilidad.AsignacionesQueOcupanAsync(vuelos.Select(v => v._id));
            m.Ocupacion = vuelos.Select(v => new FilaOcupacion
            {
                Vuelo = v,
                Capacidad = _disponibilidad.Capacidad(v),
                Confirmados = ocupan.Count(a => a.vueloId == v._id && a.estado == EstadosAsignacion.Confirmada),
                Reservados = ocupan.Count(a => a.vueloId == v._id && a.estado == EstadosAsignacion.Pendiente),
                Ingresos = ocupan.Where(a => a.vueloId == v._id && a.estado == EstadosAsignacion.Confirmada).Sum(a => a.importeTramo)
            }).ToList();

            // ---------- Actividad comercial del periodo ----------
            var compras = await _db.Compras
                .Find(Builders<Compra>.Filter.Gte(c => c.fechaCompra, d) & Builders<Compra>.Filter.Lt(c => c.fechaCompra, h)).ToListAsync();
            m.Compras = compras.Count;
            m.ComprasPagadas = compras.Count(c => c.estado == EstadosCompra.Pagada);
            m.ComprasAnuladas = compras.Count(c => c.estado == EstadosCompra.Anulada);
            m.ImportePagado = compras.Where(c => c.estado == EstadosCompra.Pagada).Sum(c => c.importe);
            var pagos = compras.SelectMany(c => c.pagos).ToList();
            m.PagosAprobados = pagos.Count(p => p.estado == EstadosPago.Aprobado);
            m.PagosRechazados = pagos.Count(p => p.estado == EstadosPago.Rechazado);
            m.PagosReversados = pagos.Count(p => p.estado == EstadosPago.Reversado);

            var reservas = await _db.Reservas
                .Find(Builders<Reserva>.Filter.Gte(r => r.fechaCreacion, d) & Builders<Reserva>.Filter.Lt(r => r.fechaCreacion, h)).ToListAsync();
            m.ReservasCanceladas = reservas.Count(r => r.estado == EstadosReserva.Cancelada);
            m.ReservasExpiradas = reservas.Count(r => r.estado == EstadosReserva.Expirada);

            return View(m);
        }
    }
}

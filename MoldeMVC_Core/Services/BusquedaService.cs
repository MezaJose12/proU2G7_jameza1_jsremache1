using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Services
{
    // MOD-02: busqueda de vuelos por origen, destino y fecha (RF-009, RF-012, pantallas 5 y 6)
    public class BusquedaService
    {
        private readonly AerolineaMongoContext _db;
        private readonly DisponibilidadService _disponibilidad;
        private readonly ItinerarioService _itinerarios;

        public BusquedaService(AerolineaMongoContext db, DisponibilidadService disponibilidad, ItinerarioService itinerarios)
        {
            _db = db;
            _disponibilidad = disponibilidad;
            _itinerarios = itinerarios;
        }

        // Listas del formulario de busqueda: aeropuertos activos y rutas con sus dias de operacion
        public async Task PrepararFormularioAsync(BusquedaVuelo modelo)
        {
            var aeropuertos = await _db.Aeropuertos.Find(a => a.activo).SortBy(a => a.localidad).ToListAsync();
            modelo.Aeropuertos = aeropuertos
                .Select(a => new SelectListItem(a.localidad + " (" + a.codigoIATA + ")", a.codigoIATA))
                .ToList();

            var rutas = await _db.Rutas.Find(r => r.activa).ToListAsync();
            modelo.Rutas = rutas
                .Select(r => new RutaDisponible
                {
                    Origen = r.origen.codigoIATA,
                    Destino = r.destino.codigoIATA,
                    Texto = r.origen.localidad + " → " + r.destino.localidad,
                    Dias = string.Join(", ", r.frecuencias.Where(f => f.activa).Select(f => f.diaSemana).Distinct().OrderBy(d => d)
                        .Select(d => VueloService.Dias[d])),
                    Tarifa = r.tarifaReferencial
                })
                .OrderBy(r => r.Texto)
                .ToList();
        }

        // Devuelve los productos vendibles con asientos suficientes para "pasajeros".
        // aplicarExpiracion = false permite usarlo en pruebas de solo lectura.
        public async Task<List<ProductoViaje>> BuscarAsync(string origenIata, string destinoIata, DateTime fecha, int pasajeros, bool aplicarExpiracion = true)
        {
            if (aplicarExpiracion) await _disponibilidad.ExpirarReservasVencidasAsync(); // DP-07, RG-18

            var dia = DateTime.SpecifyKind(fecha.Date, DateTimeKind.Utc);
            var productos = new List<ProductoViaje>();

            // 1. Vuelos directos del dia que no sean tramos de un viaje con escala (DP-09)
            var directos = await _db.Vuelos
                .Find(v => v.fechaOperacion == dia && v.ruta.origen.codigoIATA == origenIata && v.ruta.destino.codigoIATA == destinoIata)
                .ToListAsync();
            var enItinerario = await _itinerarios.VuelosEnItinerarioActivoAsync(directos.Select(v => v._id));
            productos.AddRange(directos.Where(v => !enItinerario.Contains(v._id))
                .Select(v => new ProductoViaje { Tipo = "DIRECTO", Tramos = new() { v } }));

            // 2. Ida o regreso de itinerarios con escala (Galapagos)
            productos.AddRange(await _itinerarios.BuscarProductosItinerarioAsync(origenIata, destinoIata, dia));

            // 3. Solo los vendibles, con la disponibilidad minima entre sus tramos (RF-013)
            var ocupan = await _disponibilidad.AsignacionesQueOcupanAsync(productos.SelectMany(p => p.Tramos.Select(t => t._id)));
            var resultado = new List<ProductoViaje>();
            foreach (var p in productos)
            {
                var vendible = true;
                foreach (var t in p.Tramos)
                    if (await _disponibilidad.MotivoNoVendibleAsync(t) != null) { vendible = false; break; }
                if (!vendible) continue;

                p.AsientosDisponibles = p.Tramos.Min(t => _disponibilidad.Capacidad(t) - ocupan.Count(a => a.vueloId == t._id));
                if (p.AsientosDisponibles >= Math.Max(1, pasajeros)) resultado.Add(p);
            }
            return resultado.OrderBy(p => HorarioVuelo.Salida(p.Primero)).ToList();
        }
    }
}

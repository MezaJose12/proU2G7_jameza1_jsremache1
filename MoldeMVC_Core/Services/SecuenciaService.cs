using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Services
{
    // Genera los valores "idSql" y los numeros legibles (RV00000013, CNF-000010, ...)
    // con el mismo formato que los documentos existentes: maximo actual + 1.
    // Un candado asincrono por secuencia evita que dos operaciones tomen el mismo numero.
    // Es singleton: el candado se comparte entre peticiones.
    public class SecuenciaService
    {
        private readonly AerolineaMongoContext _db;
        private readonly Dictionary<string, SemaphoreSlim> _candados = new();
        private readonly object _sync = new();

        public SecuenciaService(AerolineaMongoContext db) => _db = db;

        private SemaphoreSlim Candado(string nombre)
        {
            lock (_sync)
            {
                if (!_candados.TryGetValue(nombre, out var c))
                {
                    c = new SemaphoreSlim(1, 1);
                    _candados[nombre] = c;
                }
                return c;
            }
        }

        // Ejecuta "accion" con el siguiente numero de la secuencia, sin que otra peticion la use a la vez
        public async Task<T> ConSiguienteAsync<T>(string secuencia, Func<int, Task<T>> accion)
        {
            var candado = Candado(secuencia);
            await candado.WaitAsync();
            try
            {
                var siguiente = await MaximoAsync(secuencia) + 1;
                return await accion(siguiente);
            }
            finally
            {
                candado.Release();
            }
        }

        // Maximo actual de cada secuencia (colecciones y arreglos embebidos)
        private async Task<int> MaximoAsync(string secuencia) => secuencia switch
        {
            Secuencias.Reserva => await MaxIdSqlAsync(_db.Reservas),
            Secuencias.Asignacion => await MaxIdSqlAsync(_db.Asignaciones),
            Secuencias.Pasajero => await MaxIdSqlAsync(_db.Pasajeros),
            Secuencias.Compra => await MaxIdSqlAsync(_db.Compras),
            Secuencias.Vuelo => await MaxIdSqlAsync(_db.Vuelos),
            Secuencias.Aeropuerto => await MaxIdSqlAsync(_db.Aeropuertos),
            Secuencias.Ruta => await MaxIdSqlAsync(_db.Rutas),
            Secuencias.Aeronave => await MaxIdSqlAsync(_db.Aeronaves),
            Secuencias.Itinerario => await MaxIdSqlAsync(_db.Itinerarios),
            Secuencias.Frecuencia => await MaxEmbebidoAsync(_db.Rutas, "frecuencias"),
            Secuencias.Tramo => await MaxEmbebidoAsync(_db.Itinerarios, "tramos"),
            Secuencias.Pago => await MaxEmbebidoAsync(_db.Compras, "pagos"),
            Secuencias.Comprobante => await MaxEmbebidoAsync(_db.Compras, "comprobantes"),
            Secuencias.CheckIn => await MaxCheckInAsync(),
            Secuencias.NumeroConfirmacion => await MaxNumeroComprobanteAsync(TiposComprobante.Confirmacion, "CNF-"),
            Secuencias.NumeroFactura => await MaxNumeroComprobanteAsync(TiposComprobante.Factura, "ACAD-"),
            Secuencias.NumeroNotaCredito => await MaxNumeroComprobanteAsync(TiposComprobante.NotaCredito, "NC-ACAD-"),
            _ => throw new ArgumentException("Secuencia desconocida: " + secuencia)
        };

        private static async Task<int> MaxIdSqlAsync<T>(IMongoCollection<T> coleccion)
        {
            var doc = await coleccion.Find(Builders<T>.Filter.Empty)
                .Sort(Builders<T>.Sort.Descending("idSql"))
                .Project(Builders<T>.Projection.Include("idSql"))
                .FirstOrDefaultAsync();
            return doc == null ? 0 : doc["idSql"].ToInt32();
        }

        private static async Task<int> MaxEmbebidoAsync<T>(IMongoCollection<T> coleccion, string arreglo)
        {
            var pipeline = new[]
            {
                new BsonDocument("$unwind", "$" + arreglo),
                new BsonDocument("$group", new BsonDocument { { "_id", BsonNull.Value }, { "max", new BsonDocument("$max", "$" + arreglo + ".idSql") } })
            };
            var r = await coleccion.Aggregate<BsonDocument>(pipeline).FirstOrDefaultAsync();
            return r == null || r["max"].IsBsonNull ? 0 : r["max"].ToInt32();
        }

        private async Task<int> MaxCheckInAsync()
        {
            var a = await _db.Asignaciones.Find(x => x.checkIn != null)
                .SortByDescending(x => x.checkIn!.idSql)
                .FirstOrDefaultAsync();
            return a?.checkIn?.idSql ?? 0;
        }

        private async Task<int> MaxNumeroComprobanteAsync(string tipo, string prefijo)
        {
            var compras = await _db.Compras
                .Find(Builders<Compra>.Filter.ElemMatch(c => c.comprobantes, x => x.tipo == tipo))
                .ToListAsync();
            return compras.SelectMany(c => c.comprobantes)
                .Where(x => x.tipo == tipo && x.numero.StartsWith(prefijo))
                .Select(x => int.TryParse(x.numero.Substring(prefijo.Length), out var n) ? n : 0)
                .DefaultIfEmpty(0)
                .Max();
        }
    }

    public static class Secuencias
    {
        public const string Reserva = "reserva";
        public const string Asignacion = "asignacion";
        public const string Pasajero = "pasajero";
        public const string Compra = "compra";
        public const string Vuelo = "vuelo";
        public const string Aeropuerto = "aeropuerto";
        public const string Ruta = "ruta";
        public const string Aeronave = "aeronave";
        public const string Itinerario = "itinerario";
        public const string Frecuencia = "frecuencia";
        public const string Tramo = "tramo";
        public const string Pago = "pago";
        public const string Comprobante = "comprobante";
        public const string CheckIn = "checkin";
        public const string NumeroConfirmacion = "numero-cnf";
        public const string NumeroFactura = "numero-acad";
        public const string NumeroNotaCredito = "numero-nc";
    }
}

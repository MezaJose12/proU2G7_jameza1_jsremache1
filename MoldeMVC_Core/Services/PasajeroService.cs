using System.Text.RegularExpressions;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Services
{
    // Reglas de pasajeros (MOD-04): validacion de datos y alta sin duplicados (RF-017, RF-024)
    public class PasajeroService
    {
        private static readonly Regex SoloLetras = new(@"^[\p{L} '\-]+$", RegexOptions.Compiled);
        private static readonly Regex Pasaporte = new(@"^[A-Za-z0-9]{5,20}$", RegexOptions.Compiled);

        private readonly AerolineaMongoContext _db;
        private readonly SecuenciaService _secuencias;
        private readonly IRelojOperacion _reloj;

        public PasajeroService(AerolineaMongoContext db, SecuenciaService secuencias, IRelojOperacion reloj)
        {
            _db = db;
            _secuencias = secuencias;
            _reloj = reloj;
        }

        // Validacion de servidor de los datos de un pasajero (RF-024, RF-051).
        // "prefijo" permite asociar el error al campo correcto en formularios con listas (Pasajeros[0].Nombres).
        public async Task<ResultadoOperacion> ValidarAsync(DatosPasajero d, string prefijo = "")
        {
            var r = new ResultadoOperacion();
            Normalizar(d);

            var tipo = await _db.Catalogos
                .Find(c => c.tipo == TiposCatalogo.TipoDocumentoIdentidad && c.codigo == d.TipoDocumento)
                .FirstOrDefaultAsync();
            if (tipo == null)
                r.Error("Seleccione un tipo de documento válido.", prefijo + nameof(DatosPasajero.TipoDocumento));

            if (d.TipoDocumento == TiposDocumento.Cedula && !CedulaEcuatoriana.EsValida(d.NumeroDocumento))
                r.Error("La cédula no es válida (10 dígitos con dígito verificador correcto).", prefijo + nameof(DatosPasajero.NumeroDocumento));
            else if (d.TipoDocumento == TiposDocumento.Pasaporte && !Pasaporte.IsMatch(d.NumeroDocumento))
                r.Error("El pasaporte debe tener entre 5 y 20 letras o números.", prefijo + nameof(DatosPasajero.NumeroDocumento));

            if (string.IsNullOrWhiteSpace(d.Nombres) || !SoloLetras.IsMatch(d.Nombres))
                r.Error("Los nombres solo pueden contener letras y espacios.", prefijo + nameof(DatosPasajero.Nombres));
            if (string.IsNullOrWhiteSpace(d.Apellidos) || !SoloLetras.IsMatch(d.Apellidos))
                r.Error("Los apellidos solo pueden contener letras y espacios.", prefijo + nameof(DatosPasajero.Apellidos));

            if (d.FechaNacimiento != null)
            {
                var hoy = _reloj.Ahora.Date;
                if (d.FechaNacimiento.Value.Date > hoy)
                    r.Error("La fecha de nacimiento no puede ser futura.", prefijo + nameof(DatosPasajero.FechaNacimiento));
                else if (d.FechaNacimiento.Value.Date < hoy.AddYears(-120))
                    r.Error("Revise la fecha de nacimiento.", prefijo + nameof(DatosPasajero.FechaNacimiento));
            }
            return r;
        }

        // Busca al pasajero por tipo y numero de documento (indice unico existente) o lo crea.
        // Si ya existe, actualiza sus datos de contacto sin cambiar su identificacion.
        public async Task<Pasajero> ObtenerOCrearAsync(DatosPasajero d)
        {
            Normalizar(d);
            var existente = await _db.Pasajeros
                .Find(p => p.tipoDocumento.codigo == d.TipoDocumento && p.numeroDocumento == d.NumeroDocumento)
                .FirstOrDefaultAsync();

            if (existente != null)
            {
                var update = Builders<Pasajero>.Update
                    .Set(p => p.nombres, d.Nombres)
                    .Set(p => p.apellidos, d.Apellidos);
                if (d.FechaNacimiento != null) update = update.Set(p => p.fechaNacimiento, FechaBd(d.FechaNacimiento.Value));
                if (!string.IsNullOrWhiteSpace(d.Correo)) update = update.Set(p => p.correo, d.Correo);
                if (!string.IsNullOrWhiteSpace(d.Telefono)) update = update.Set(p => p.telefono, d.Telefono);
                await _db.Pasajeros.UpdateOneAsync(p => p._id == existente._id, update);
                return await _db.Pasajeros.Find(p => p._id == existente._id).FirstAsync();
            }

            var tipo = await _db.Catalogos
                .Find(c => c.tipo == TiposCatalogo.TipoDocumentoIdentidad && c.codigo == d.TipoDocumento)
                .FirstAsync();

            return await _secuencias.ConSiguienteAsync(Secuencias.Pasajero, async idSql =>
            {
                var nuevo = new Pasajero
                {
                    _id = ObjectId.GenerateNewId().ToString(),
                    idSql = idSql,
                    tipoDocumento = new TipoDocumento { codigo = tipo.codigo, descripcion = tipo.descripcion },
                    numeroDocumento = d.NumeroDocumento,
                    nombres = d.Nombres,
                    apellidos = d.Apellidos,
                    fechaNacimiento = d.FechaNacimiento == null ? null : FechaBd(d.FechaNacimiento.Value),
                    correo = string.IsNullOrWhiteSpace(d.Correo) ? null : d.Correo,
                    telefono = string.IsNullOrWhiteSpace(d.Telefono) ? null : d.Telefono,
                    fechaRegistro = _reloj.Ahora
                };

                try
                {
                    await _db.Pasajeros.InsertOneAsync(nuevo);
                    return nuevo;
                }
                catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
                {
                    // Otra peticion lo registro al mismo tiempo: se usa el existente
                    return await _db.Pasajeros
                        .Find(p => p.tipoDocumento.codigo == d.TipoDocumento && p.numeroDocumento == d.NumeroDocumento)
                        .FirstAsync();
                }
            });
        }

        private static void Normalizar(DatosPasajero d)
        {
            d.TipoDocumento = (d.TipoDocumento ?? "").Trim().ToUpperInvariant();
            d.NumeroDocumento = (d.NumeroDocumento ?? "").Trim().ToUpperInvariant();
            d.Nombres = Regex.Replace((d.Nombres ?? "").Trim(), @"\s+", " ");
            d.Apellidos = Regex.Replace((d.Apellidos ?? "").Trim(), @"\s+", " ");
            d.Correo = string.IsNullOrWhiteSpace(d.Correo) ? null : d.Correo.Trim().ToLowerInvariant();
            d.Telefono = string.IsNullOrWhiteSpace(d.Telefono) ? null : d.Telefono.Trim();
        }

        private static DateTime FechaBd(DateTime fecha) => DateTime.SpecifyKind(fecha.Date, DateTimeKind.Utc);
    }

    // Validacion de cedula ecuatoriana (modulo 10), igual que en el proyecto original
    public static class CedulaEcuatoriana
    {
        public static bool EsValida(string? numero)
        {
            if (string.IsNullOrWhiteSpace(numero) || numero.Length != 10 || !numero.All(char.IsDigit))
                return false;

            var provincia = (numero[0] - '0') * 10 + (numero[1] - '0');
            if (provincia < 1 || provincia > 24 || numero[2] - '0' > 5)
                return false;

            var suma = 0;
            for (var i = 0; i < 9; i++)
            {
                var digito = numero[i] - '0';
                if (i % 2 == 0)
                {
                    digito *= 2;
                    if (digito > 9) digito -= 9;
                }
                suma += digito;
            }
            return (10 - suma % 10) % 10 == numero[9] - '0';
        }
    }
}

using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Services
{
    // MOD-03 / MOD-10: programacion de vuelos y asignacion de aeronaves (DP-02, DP-03, RF-011, RF-018 a RF-020)
    // Reemplaza al trigger trg_Vuelo_Validar de la version SQL.
    public class VueloService
    {
        public static readonly string[] Dias = { "", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo" };

        private readonly AerolineaMongoContext _db;
        private readonly SecuenciaService _secuencias;
        private readonly IAuditoriaService _auditoria;
        private readonly PoliticasOptions _politicas;

        public VueloService(AerolineaMongoContext db, SecuenciaService secuencias, IAuditoriaService auditoria, IOptions<PoliticasOptions> politicas)
        {
            _db = db;
            _secuencias = secuencias;
            _auditoria = auditoria;
            _politicas = politicas.Value;
        }

        // 1 = lunes ... 7 = domingo (igual que frecuencias.diaSemana)
        public static int DiaSemana(DateTime fecha) => ((int)fecha.DayOfWeek + 6) % 7 + 1;

        // Valida las reglas de negocio y arma el documento con los datos EMBEBIDOS (instantanea de ruta, frecuencia y aeronave)
        public async Task<ResultadoOperacion<Vuelo>> ValidarYArmarAsync(VueloForm form, Vuelo? original)
        {
            var r = new ResultadoOperacion<Vuelo>();

            // 1. Ruta y frecuencia elegidas (la frecuencia vive embebida dentro de la ruta)
            var ruta = await _db.Rutas
                .Find(Builders<Ruta>.Filter.ElemMatch(x => x.frecuencias, f => f.idSql == form.frecuenciaIdSql))
                .FirstOrDefaultAsync();
            if (ruta == null) return r.Error("Seleccione una frecuencia válida.", nameof(VueloForm.frecuenciaIdSql));
            var frecuencia = ruta.frecuencias.First(f => f.idSql == form.frecuenciaIdSql);

            // Fecha sin hora y marcada UTC, igual que los vuelos existentes
            var fecha = DateTime.SpecifyKind(form.fechaOperacion!.Value.Date, DateTimeKind.Utc);

            // 2. RF-011 / RT-02: la fecha debe caer en el dia autorizado por la frecuencia
            var dia = DiaSemana(fecha);
            if (dia != frecuencia.diaSemana)
                r.Error($"La fecha cae {Dias[dia]}, pero esta frecuencia opera los {Dias[frecuencia.diaSemana]}.", nameof(VueloForm.fechaOperacion));

            // 3. Los vuelos nuevos solo sobre rutas y frecuencias activas
            if (original == null && (!frecuencia.activa || !ruta.activa))
                r.Error("La ruta o la frecuencia está inactiva.", nameof(VueloForm.frecuenciaIdSql));

            // 4. El estado debe existir en el catalogo; un vuelo COMPLETADO no se modifica
            if (!await _db.Catalogos.Find(c => c.tipo == TiposCatalogo.EstadoVuelo && c.codigo == form.estado).AnyAsync())
                r.Error("Seleccione un estado válido.", nameof(VueloForm.estado));
            if (original?.estado == EstadosVuelo.Completado)
                r.Error("Un vuelo completado ya no se puede modificar.");

            // 5. No se repite la misma frecuencia en la misma fecha
            var filtroDuplicado = Builders<Vuelo>.Filter.Eq(v => v.frecuencia.idSql, frecuencia.idSql)
                                & Builders<Vuelo>.Filter.Eq(v => v.fechaOperacion, fecha);
            if (original != null) filtroDuplicado &= Builders<Vuelo>.Filter.Ne(v => v._id, original._id);
            if (await _db.Vuelos.Find(filtroDuplicado).AnyAsync())
                r.Error("Ya existe un vuelo de esta frecuencia en esa fecha.", nameof(VueloForm.fechaOperacion));

            // 6. Aeronave opcional (DP-02). Un vuelo sin aeronave queda sin vender.
            Aeronave? aeronave = null;
            if (!string.IsNullOrEmpty(form.aeronaveId))
            {
                if (ObjectId.TryParse(form.aeronaveId, out _))
                    aeronave = await _db.Aeronaves.Find(a => a._id == form.aeronaveId).FirstOrDefaultAsync();

                if (aeronave == null)
                {
                    r.Error("Seleccione una aeronave válida.", nameof(VueloForm.aeronaveId));
                }
                else
                {
                    // RF-020: no se asigna una aeronave NO_DISPONIBLE
                    var cambiaAeronave = original?.aeronave?.aeronaveId != aeronave._id;
                    if (cambiaAeronave && aeronave.estado != EstadosAeronave.Disponible)
                        r.Error("La aeronave seleccionada no está disponible.", nameof(VueloForm.aeronaveId));

                    // RT-01: capacidad maxima de la flota
                    if (aeronave.modelo.capacidadAsientos > _politicas.CapacidadMaximaAsientos)
                        r.Error($"La aeronave supera la capacidad máxima de {_politicas.CapacidadMaximaAsientos} asientos.", nameof(VueloForm.aeronaveId));

                    // RF-019 / DP-03: sin solapamiento (con margenes) y con continuidad de aeropuerto
                    if (form.estado != EstadosVuelo.Cancelado)
                    {
                        var candidato = new Vuelo
                        {
                            _id = original?._id ?? "",
                            fechaOperacion = fecha,
                            estado = form.estado,
                            ruta = new RutaVuelo { origen = ruta.origen, destino = ruta.destino },
                            frecuencia = new FrecuenciaVuelo { horaSalida = frecuencia.horaSalida, horaLlegada = frecuencia.horaLlegada }
                        };
                        foreach (var conflicto in await ConflictosAeronaveAsync(aeronave, candidato))
                            r.Error(conflicto, nameof(VueloForm.aeronaveId));
                    }
                }
            }

            // 7. Un vuelo con asientos asignados no cambia su programacion ni pierde la aeronave (RG-04)
            if (original != null)
            {
                var cambiaProgramacion = original.frecuencia.idSql != frecuencia.idSql || original.fechaOperacion != fecha;
                var quitaAeronave = original.aeronave != null && aeronave == null;
                if ((cambiaProgramacion || quitaAeronave) && await TieneAsignacionesActivasAsync(original._id))
                    r.Error("El vuelo tiene asientos asignados: no se puede cambiar su frecuencia o fecha, ni quitarle la aeronave.");

                // Una nueva aeronave debe tener los asientos que ya se vendieron (RG-04)
                if (aeronave != null && original.aeronave?.aeronaveId != aeronave._id)
                {
                    var asientosVendidos = await _db.Asignaciones
                        .Find(Builders<Asignacion>.Filter.Eq(a => a.vueloId, original._id)
                            & Builders<Asignacion>.Filter.In(a => a.estado, EstadosAsignacion.Ocupan))
                        .Project(a => a.numeroAsiento).ToListAsync();
                    var disponibles = aeronave.asientos.Select(a => a.numeroAsiento).ToHashSet();
                    if (asientosVendidos.Any(n => !disponibles.Contains(n)))
                        r.Error("La nueva aeronave no tiene todos los asientos ya reservados en este vuelo.", nameof(VueloForm.aeronaveId));
                }
            }

            if (!r.Exito) return r;

            r.Valor = new Vuelo
            {
                _id = original?._id ?? ObjectId.GenerateNewId().ToString(),
                idSql = original?.idSql ?? 0,
                fechaOperacion = fecha,
                estado = form.estado,
                ruta = new RutaVuelo
                {
                    rutaId = ruta._id,
                    tarifaReferencial = ruta.tarifaReferencial,
                    origen = ruta.origen,
                    destino = ruta.destino
                },
                frecuencia = new FrecuenciaVuelo
                {
                    idSql = frecuencia.idSql,
                    diaSemana = frecuencia.diaSemana,
                    horaSalida = frecuencia.horaSalida,
                    horaLlegada = frecuencia.horaLlegada
                },
                aeronave = aeronave == null ? null : new AeronaveVuelo
                {
                    aeronaveId = aeronave._id,
                    matricula = aeronave.matricula,
                    modelo = aeronave.modelo.nombre,
                    fabricante = aeronave.modelo.fabricante,
                    capacidadAsientos = aeronave.modelo.capacidadAsientos
                }
            };
            return r;
        }

        // DP-03: intervalo operativo = [salida - preparacion, llegada + liberacion].
        // RG-06: sin superposicion. RG-07: el origen coincide con el destino del vuelo anterior,
        // y el destino con el origen del vuelo siguiente.
        public async Task<List<string>> ConflictosAeronaveAsync(Aeronave aeronave, Vuelo candidato)
        {
            var conflictos = new List<string>();
            var desde = candidato.fechaOperacion.AddDays(-1);
            var hasta = candidato.fechaOperacion.AddDays(1);

            var filtro = Builders<Vuelo>.Filter.Eq(v => v.aeronave!.aeronaveId, aeronave._id)
                       & Builders<Vuelo>.Filter.Ne(v => v.estado, EstadosVuelo.Cancelado)
                       & Builders<Vuelo>.Filter.Gte(v => v.fechaOperacion, desde)
                       & Builders<Vuelo>.Filter.Lte(v => v.fechaOperacion, hasta);
            if (!string.IsNullOrEmpty(candidato._id)) filtro &= Builders<Vuelo>.Filter.Ne(v => v._id, candidato._id);
            var otros = await _db.Vuelos.Find(filtro).ToListAsync();

            var inicio = HorarioVuelo.Salida(candidato).AddMinutes(-_politicas.PreparacionAeronaveMinutos);
            var fin = HorarioVuelo.Llegada(candidato).AddMinutes(_politicas.LiberacionAeronaveMinutos);

            foreach (var o in otros)
            {
                var oInicio = HorarioVuelo.Salida(o).AddMinutes(-_politicas.PreparacionAeronaveMinutos);
                var oFin = HorarioVuelo.Llegada(o).AddMinutes(_politicas.LiberacionAeronaveMinutos);
                if (inicio < oFin && oInicio < fin)
                    conflictos.Add($"La aeronave {aeronave.matricula} ya opera {o.RutaTexto} el {o.FechaTexto} de {o.HorarioTexto} (se cruzan los márgenes de {_politicas.PreparacionAeronaveMinutos} min).");
            }

            var anterior = otros.Where(o => HorarioVuelo.Llegada(o) <= HorarioVuelo.Salida(candidato))
                                .OrderByDescending(HorarioVuelo.Llegada).FirstOrDefault();
            if (anterior != null && anterior.ruta.destino.codigoIATA != candidato.ruta.origen.codigoIATA)
                conflictos.Add($"Antes de este vuelo la aeronave {aeronave.matricula} termina en {anterior.ruta.destino.codigoIATA} ({anterior.RutaTexto}), no en {candidato.ruta.origen.codigoIATA}.");

            var siguiente = otros.Where(o => HorarioVuelo.Salida(o) >= HorarioVuelo.Llegada(candidato))
                                 .OrderBy(HorarioVuelo.Salida).FirstOrDefault();
            if (siguiente != null && siguiente.ruta.origen.codigoIATA != candidato.ruta.destino.codigoIATA)
                conflictos.Add($"Después de este vuelo la aeronave {aeronave.matricula} debe salir de {siguiente.ruta.origen.codigoIATA} ({siguiente.RutaTexto}), pero quedaría en {candidato.ruta.destino.codigoIATA}.");

            return conflictos;
        }

        // Reemplaza a usp_GenerarVuelos: crea los vuelos de cada frecuencia activa en el rango de fechas,
        // sin aeronave (DP-02: no se venden hasta que el administrador asigne una) y sin duplicar.
        public async Task<ResultadoOperacion<int>> GenerarVuelosAsync(DateTime desde, DateTime hasta, string usuario)
        {
            var r = new ResultadoOperacion<int>();
            desde = DateTime.SpecifyKind(desde.Date, DateTimeKind.Utc);
            hasta = DateTime.SpecifyKind(hasta.Date, DateTimeKind.Utc);
            if (hasta < desde) return r.Error("La fecha final debe ser posterior a la inicial.");
            if ((hasta - desde).TotalDays > 365) return r.Error("El rango no puede superar un año.");

            var rutas = await _db.Rutas.Find(x => x.activa).ToListAsync();
            var existentes = (await _db.Vuelos
                    .Find(Builders<Vuelo>.Filter.Gte(v => v.fechaOperacion, desde) & Builders<Vuelo>.Filter.Lte(v => v.fechaOperacion, hasta))
                    .Project(v => new { v.frecuencia.idSql, v.fechaOperacion }).ToListAsync())
                .Select(x => (x.idSql, x.fechaOperacion.Date)).ToHashSet();

            var nuevos = new List<Vuelo>();
            for (var fecha = desde; fecha <= hasta; fecha = fecha.AddDays(1))
            {
                var dia = DiaSemana(fecha);
                foreach (var ruta in rutas)
                    foreach (var f in ruta.frecuencias.Where(f => f.activa && f.diaSemana == dia))
                    {
                        if (existentes.Contains((f.idSql, fecha.Date))) continue;
                        nuevos.Add(new Vuelo
                        {
                            _id = ObjectId.GenerateNewId().ToString(),
                            fechaOperacion = fecha,
                            estado = EstadosVuelo.Programado,
                            ruta = new RutaVuelo { rutaId = ruta._id, tarifaReferencial = ruta.tarifaReferencial, origen = ruta.origen, destino = ruta.destino },
                            frecuencia = new FrecuenciaVuelo { idSql = f.idSql, diaSemana = f.diaSemana, horaSalida = f.horaSalida, horaLlegada = f.horaLlegada },
                            aeronave = null
                        });
                    }
            }

            if (nuevos.Count > 0)
            {
                await _secuencias.ConSiguienteAsync(Secuencias.Vuelo, async primerId =>
                {
                    for (var i = 0; i < nuevos.Count; i++) nuevos[i].idSql = primerId + i;
                    await _db.Vuelos.InsertManyAsync(nuevos);
                    return true;
                });
            }

            _auditoria.Registrar(usuario, "GenerarVuelos", "vuelos", null, $"OK {nuevos.Count} vuelos {desde:dd/MM/yyyy}-{hasta:dd/MM/yyyy}");
            r.Valor = nuevos.Count;
            r.Mensaje = nuevos.Count == 0 ? "No había vuelos nuevos que generar en ese rango." : $"Se generaron {nuevos.Count} vuelos sin aeronave asignada.";
            return r;
        }

        public async Task<ResultadoOperacion<Vuelo>> CrearAsync(VueloForm form, string usuario)
        {
            var r = await ValidarYArmarAsync(form, null);
            if (!r.Exito) return r;

            var vuelo = r.Valor!;
            try
            {
                await _secuencias.ConSiguienteAsync(Secuencias.Vuelo, async idSql =>
                {
                    vuelo.idSql = idSql;
                    await _db.Vuelos.InsertOneAsync(vuelo);
                    return true;
                });
                _auditoria.Registrar(usuario, "CrearVuelo", "vuelos", vuelo._id, "OK");
            }
            catch (MongoWriteException ex)
            {
                r.Error(MensajeMongo(ex));
            }
            return r;
        }

        public async Task<ResultadoOperacion<Vuelo>> ActualizarAsync(Vuelo original, VueloForm form, string usuario)
        {
            var r = await ValidarYArmarAsync(form, original);
            if (!r.Exito) return r;

            try
            {
                var resultado = await _db.Vuelos.ReplaceOneAsync(v => v._id == original._id, r.Valor!);
                if (resultado.MatchedCount == 0) return r.Error("El vuelo ya no existe.");
                _auditoria.Registrar(usuario, "ActualizarVuelo", "vuelos", original._id, "OK");
            }
            catch (MongoWriteException ex)
            {
                r.Error(MensajeMongo(ex));
            }
            return r;
        }

        // RF-048: no se elimina un vuelo referenciado (asignaciones o itinerarios)
        public async Task<ResultadoOperacion> EliminarAsync(string id, string usuario)
        {
            var r = new ResultadoOperacion();
            var tieneAsignaciones = await _db.Asignaciones.Find(a => a.vueloId == id).AnyAsync();
            var enItinerario = await _db.Itinerarios
                .Find(Builders<Itinerario>.Filter.ElemMatch(i => i.tramos, t => t.vueloId == id)).AnyAsync();
            if (tieneAsignaciones || enItinerario)
                return r.Error("No se puede eliminar: el vuelo tiene asientos asignados o forma parte de un itinerario. Puede cambiar su estado a CANCELADO.");

            await _db.Vuelos.DeleteOneAsync(v => v._id == id);
            _auditoria.Registrar(usuario, "EliminarVuelo", "vuelos", id, "OK");
            return r;
        }

        private async Task<bool> TieneAsignacionesActivasAsync(string vueloId) =>
            await _db.Asignaciones.Find(Builders<Asignacion>.Filter.Eq(a => a.vueloId, vueloId)
                & Builders<Asignacion>.Filter.In(a => a.estado, EstadosAsignacion.Ocupan)).AnyAsync();

        // RT-07: mensajes sin detalles internos
        private static string MensajeMongo(MongoWriteException ex)
        {
            if (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
                return "Ya existe un vuelo con los mismos datos.";
            if (ex.WriteError?.Code == 121)
                return "Los datos del vuelo no cumplen el formato requerido. Revise los campos.";
            return "No se pudo guardar el vuelo. Intente nuevamente.";
        }
    }
}

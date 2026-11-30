# 18.1 Registro de decisiones pendientes — versión ASP.NET Core + MongoDB

**Origen:** «Registro de decisiones pendientes – Políticas propuestas» (primera entrega, SQL Server).
**Qué cambia:** las políticas se mantienen. Cambia **cómo** se aplican: sin modificar `AerolineaVIP_MongoBD` ni `AerolineaCore_Identity`.

## 0. Reglas de adaptación (válidas para todas las DP)

| Elemento de la versión SQL | Sustituto en Core, sin tocar las bases |
|---|---|
| Tabla `ParametroPolitica`, claves del `Web.config` | Sección `Politicas` de `appsettings.json`, leída con `IOptions<PoliticasOptions>`. |
| Triggers (`trg_Vuelo_Validar`, `trg_Pago_Validar`, `trg_CheckIn_Validar`, `trg_TramoItinerario_Validar`) | Validaciones en servicios de dominio (`Services/`), ejecutadas antes de cada escritura. |
| Vistas SQL (`vw_*`) | Cálculo en servicios y propiedades calculadas `[BsonIgnore]` de los modelos. |
| `usp_GenerarVuelos` | `VueloService.GenerarVuelosAsync(desde, hasta)`: inserta vuelos PROGRAMADO, sin aeronave, con el mismo formato que los existentes. |
| Índices únicos filtrados (`UX_*`) | Filtros atómicos (`FindOneAndUpdateAsync` con condición de estado) y verificación doble en el servicio. |
| Estado nuevo `SOLICITUD_CANCELACION` (migración SQL) | **Eliminado.** Solo se usan los estados que ya existen en `catalogos`. |
| Cola de «revisiones operativas» (tabla nueva) | Consulta calculada: reservas activas cuyo vuelo está CANCELADO. |
| Actualización de `DatosEmisor` por script | Se lee `datosEmisor` tal como está; la leyenda académica ya existe. |

Estados disponibles en `catalogos` (no se agregan otros):

- **Reserva:** PENDIENTE, CONFIRMADA, CANCELADA, EXPIRADA.
- **Asignación:** PENDIENTE (ocupa, morado), CONFIRMADA (ocupa, rojo), CANCELADA y LIBERADA (no ocupan, verde).
- **Compra:** PENDIENTE, PAGADA, ANULADA.
- **Pago:** PENDIENTE, APROBADO, RECHAZADO, REVERSADO.
- **Comprobante:** EMITIDO, ANULADO. Tipos: CONFIRMACION, FACTURA, NOTA_CREDITO.
- **Check-in:** COMPLETADO, ANULADO.
- **Vuelo:** PROGRAMADO, CONFIRMADO, COMPLETADO, CANCELADO.
- **Aeronave:** DISPONIBLE, NO_DISPONIBLE.
- **Itinerario:** ACTIVO, INACTIVO.

Parámetros propuestos para `appsettings.json`:

```json
"Politicas": {
  "ReservaRetencionMinutos": 30,
  "PreparacionAeronaveMinutos": 30,
  "LiberacionAeronaveMinutos": 30,
  "ConexionMinimaMinutos": 60,
  "CancelacionAnticipacionMinimaHoras": 24,
  "CancelacionReembolsoCompletoDesdeHoras": 48,
  "CancelacionReembolsoParcialPorcentaje": 50,
  "CheckInAperturaHoras": 24,
  "CheckInCierreMinutos": 60,
  "ZonaHorariaOperacion": "SA Pacific Standard Time"
}
```

`ZonaHorariaOperacion` corresponde a Ecuador continental, UTC−5. Se usa para combinar `fechaOperacion` con la hora de la frecuencia.

Las 15 políticas siguen **pendientes de aprobación** del docente; ninguna se presenta como aprobada.

**Regla del grupo:** las bases de datos no se modifican (ni esquema, ni índices, ni colecciones nuevas). Cualquier regla que necesite un cambio en la BD queda **PENDIENTE** y se cubre en código mientras tanto:

| Pendiente | Motivo | Cobertura actual en código |
|---|---|---|
| Índice único parcial de asiento por vuelo | Crear un índice modifica la BD | **Resuelto en código:** candado asíncrono por vuelo (`SemaphoreSlim`), verificación doble y compensación en `ReservaService`. Limitación: una sola instancia |
| Colección `auditoria` (RF-049) | Crear una colección modifica la BD | `IAuditoriaService` registra en el log de la aplicación |

---

## DP-01. Aeropuerto de Galápagos

1. **Situación.** El enunciado no indica qué aeropuerto de Galápagos usa la ruta dominical.
2. **Política.** Un único aeropuerto, el documento de `aeropuertos` con `codigoIATA = "GPS"` (ya existe), que se muestra como «Galápagos (GPS)».
3. **Justificación.** Es el dato que ya tiene la BD; cambiarlo es editar un documento, no la aplicación.
4. **Consecuencias.** Pantallas 1, 5, 6, 8, 10, 12, 18 y 21. Colecciones `aeropuertos`, `rutas` (origen y destino embebidos), `vuelos` (instantánea) e `itinerarios`.
5. **Reglas derivadas.** RG-01: los itinerarios a o desde Galápagos usan el aeropuerto GPS. RG-02: solo Administrador o SuperAdmin edita aeropuertos. Editar un aeropuerto **no** reescribe la instantánea de los vuelos COMPLETADO.
6. **Restricciones.** No se crean aeropuertos duplicados (índice único `codigoIATA`, ya existente). Un aeropuerto inactivo no aparece en la búsqueda.
7. **Aprobación.** Requiere aprobación del docente. Mientras tanto se trata como un dato modificable.

## DP-02. Asignación de los tres jets

1. **Situación.** No hay una asignación aprobada de AV-01, AV-02 y AV-03 a los vuelos.
2. **Política.** Cada vuelo tiene como máximo una aeronave (`vuelos.aeronave`, nula si no tiene). Un vuelo sin aeronave queda PROGRAMADO y **no se vende**. Solo Administrador o SuperAdmin asigna o cambia la aeronave (pantalla 18), mientras el vuelo no esté COMPLETADO ni CANCELADO, validando DP-03. Solo se asignan aeronaves con `estado = DISPONIBLE`.
3. **Justificación.** Las tres aeronaves comparten la distribución de 7 asientos, así que cambiar de aeronave no invalida los asientos ya reservados.
4. **Consecuencias.** Pantallas 6, 7, 8, 18, 19 y 21. Al asignar, se escribe la instantánea `aeronave { aeronaveId, matricula, modelo, fabricante, capacidadAsientos }` con el mismo formato que los vuelos existentes.
5. **Reglas derivadas.** RG-03: un vuelo sin aeronave no se comercializa. RG-04: el cambio de aeronave conserva las asignaciones. RF-020: se rechaza una aeronave NO_DISPONIBLE.
6. **Restricciones.** RT-01 (capacidad 7) y RT-03 (sin solapamiento). Lo valida `VueloService` antes de `ReplaceOneAsync`/`UpdateOneAsync`.
7. **Aprobación.** Requiere aprobación. La asignación actual de la BD se usa como ejemplo.

## DP-03. Tiempos de preparación y desplazamiento

1. **Situación.** No están definidos los tiempos entre dos vuelos de una misma aeronave.
2. **Política.** El intervalo operativo va desde `PreparacionAeronaveMinutos` (30) antes de la salida hasta `LiberacionAeronaveMinutos` (30) después de la llegada. Las horas se calculan con `fechaOperacion` + `frecuencia.horaSalida`/`horaLlegada`. Una aeronave solo toma un vuelo cuyo origen sea el destino de su vuelo anterior; si no, se informa un conflicto. Los dos valores son parámetros de `appsettings.json`.
3. **Justificación.** El margen detecta solapamientos que la hora de salida sola no muestra. La continuidad evita que una aeronave «aparezca» en otro aeropuerto.
4. **Consecuencias.** Pantallas 18 («Consultar conflictos») y 19. Reemplaza al trigger `trg_Vuelo_Validar` con `VueloService.ValidarAsignacionAeronaveAsync`.
5. **Reglas derivadas.** RG-05: el intervalo incluye preparación y liberación. RG-06: dos vuelos de la misma aeronave no superponen intervalos (RF-019, RF-047). RG-07: el origen de un vuelo coincide con el destino del vuelo anterior de esa aeronave.
6. **Restricciones.** Se ignoran los vuelos CANCELADO. La validación usa los vuelos del mismo día y de los días contiguos.
7. **Aprobación.** Requiere aprobación; los valores son parametrizables.

## DP-04. Tarifas y moneda

1. **Situación.** No hay una matriz de tarifas aprobada.
2. **Política.** Moneda única **USD** (catálogo `Moneda`). La tarifa por pasajero y por tramo se toma de `rutas.tarifaReferencial`, que es igual para todos. El servidor calcula el importe y lo copia en `asignaciones.importeTramo` al reservar; un cambio posterior de tarifa no afecta las reservas hechas. Los importes se guardan como **enteros (Int32)**, igual que en la BD.
3. **Justificación.** Es un cálculo verificable y coincide con los wireframes (ida a Galápagos: 2 pasajeros × (450 + 650) = 2 200 USD). Guardar el importe en la asignación protege las compras ya hechas.
4. **Consecuencias.** Pantallas 10, 11, 12, 13, 16 y 21. Colecciones `rutas`, `asignaciones` y `compras`.
5. **Reglas derivadas.** RG-08: total = Σ (tarifa del tramo × pasajeros). RG-09: el servidor ignora cualquier importe que envíe el navegador. RG-10: el importe del tramo queda fijo al reservar.
6. **Restricciones.** Las tarifas de ejemplo (450 y 650) se identifican como ejemplos.
7. **Aprobación.** Requiere aprobación (importes comerciales).

## DP-05. Impuestos y comprobantes

1. **Situación.** No se definieron los impuestos ni los documentos exigibles.
2. **Política.** Solo se emiten comprobantes **académicos**, embebidos en `compras.comprobantes[]`, con los tipos que ya existen: **CONFIRMACION** (`CNF-000001`), **FACTURA** = comprobante de venta académico (`ACAD-000001`), solo con un pago APROBADO, y **NOTA_CREDITO** = reembolso simulado (DP-08). No se desglosan impuestos. El emisor y la leyenda se leen de `datosEmisor`, **sin modificarlo**; su identificación ya dice «PENDIENTE DE DEFINICIÓN (DP-05)».
3. **Justificación.** Cumple la pantalla 16 sin aparentar validez tributaria. La versión SQL actualizaba el emisor con un script; aquí se muestra tal como está.
4. **Consecuencias.** Pantallas 12 y 16 (imprimir o guardar como PDF desde el navegador). El número siguiente se calcula con el mayor número existente del mismo prefijo, más 1.
5. **Reglas derivadas.** RG-11: todo comprobante muestra `datosEmisor.leyendaComprobante`. RG-12: FACTURA solo con la compra PAGADA. RF-033/RF-034: un cliente solo ve los comprobantes de sus propias reservas.
6. **Restricciones.** Un comprobante no sustituye el registro del pago.
7. **Aprobación.** Requiere aprobación.

## DP-06. Proveedor de pagos

1. **Situación.** No se eligió un proveedor de pagos.
2. **Política.** Pago **simulado**. Se rechaza si el número de prueba termina en `0000` y se aprueba en los demás casos. Cada intento se agrega a `compras.pagos[]` con `metodoPago`, `marcaTarjeta`, `ultimosCuatroDigitos`, `nombreTitular`, `codigoOperacion = SIM-{codigoReserva}-{nn}`, `esSimulado = true` y `mensajeResultado`. **Nunca** se guardan el número completo, el vencimiento ni el CVV. Con un pago APROBADO, la compra pasa a PAGADA, la reserva a CONFIRMADA y sus asignaciones a CONFIRMADA. Un rechazo deja todo en PENDIENTE.
3. **Justificación.** Es determinista, muestra ambos resultados y no guarda datos sensibles (RNF-018).
4. **Consecuencias.** Pantallas 11, 12, 13 y 21. Las marcas y longitudes se validan con `catalogos` (tipo `MarcaTarjeta`: `longitudNumero`, `longitudCodigoSeguridad`, `prefijosReferencia`).
5. **Reglas derivadas.** RG-13: solo se paga una reserva PENDIENTE y vigente (DP-07). RG-14: una compra tiene un único pago APROBADO. La aprobación usa `UpdateOneAsync` con filtro `estado = PENDIENTE` (atómico) y `claveIdempotencia` evita duplicados (RF-034, CP-028). RG-15: los estados cambian solo tras un pago aprobado.
6. **Restricciones.** Si falla una escritura posterior a la aprobación, se compensa: la reserva y las asignaciones se reintentan, y el pago queda registrado (RNF-012).
7. **Aprobación.** Requiere aprobación.

## DP-07. Duración de una reserva pendiente

1. **Situación.** No se definió cuánto tiempo una reserva sin pago retiene sus asientos.
2. **Política.** `fechaExpiracion = fechaCreacion + ReservaRetencionMinutos` (30), sin pasar de la salida del primer tramo. Al vencer, la reserva pasa a **EXPIRADA** y sus asignaciones PENDIENTE a **LIBERADA**. Sin tareas en segundo plano, la expiración se aplica **al consultar**: antes de calcular disponibilidad, al listar reservas y antes de cobrar.
3. **Justificación.** Treinta minutos dan tiempo para pagar y no bloquean el inventario de 7 asientos.
4. **Consecuencias.** Pantallas 7, 8 y 10 a 13. `ReservaService.ExpirarVencidasAsync()` hace un `UpdateManyAsync` con filtro `estado = PENDIENTE` y `fechaExpiracion < ahora`.
5. **Reglas derivadas.** RG-16, RG-17 y RG-18 (sin cambios respecto de la versión SQL).
6. **Restricciones.** Las reservas históricas con 24 h de retención no se modifican.
7. **Aprobación.** Requiere aprobación; el valor es parametrizable.

## DP-08. Cancelaciones y reembolsos

1. **Situación.** No se aprobaron las condiciones de cancelación y reembolso.
2. **Política.** Se cancela la reserva completa, nunca un solo pasajero o tramo, y siempre con confirmación.
   - **PENDIENTE:** se cancela sin penalización. Reserva → CANCELADA, asignaciones → CANCELADA, compra PENDIENTE → ANULADA.
   - **CONFIRMADA (pagada):** se permite hasta `CancelacionAnticipacionMinimaHoras` (24) antes del primer tramo. El reembolso es del 100 % con más de 48 h de anticipación y del 50 % entre 24 y 48 h. Reserva → CANCELADA, asignaciones → CANCELADA, compra → ANULADA, pago APROBADO → **REVERSADO** y se emite una **NOTA_CREDITO** por el importe reembolsado.
   - **No se cancela** con menos de 24 h, con check-in COMPLETADO, ni una reserva CANCELADA o EXPIRADA.
   - Como la BD guarda los importes como enteros, el reembolso se redondea al dólar. El documento `comprobantes[]` no tiene campo de importe, así que el monto reembolsado se muestra al usuario y en el log de auditoría, pero no se guarda (agregar el campo modificaría la BD).

   **Cambio respecto de la versión SQL:** se elimina el estado SOLICITUD_CANCELACION y su migración. La cancelación se **ejecuta**, en lugar de solo registrarse, porque usa únicamente estados existentes.
3. **Justificación.** El escalonamiento es verificable. El reembolso es solo un documento académico, sin movimiento de dinero.
4. **Consecuencias.** Pantallas 13, 14 y 16, y 7/8 (asientos liberados). Colecciones `reservas`, `asignaciones` y `compras`.
5. **Reglas derivadas.** RG-19, RG-20 y RG-21. Las escrituras siguen un orden con compensación: compra → asignaciones → reserva.
6. **Restricciones.** Un Counter solo cancela reservas PENDIENTE (DP-13).
7. **Aprobación.** Requiere aprobación. Los plazos y porcentajes son parámetros.

## DP-09. Comercialización de tramos individuales

1. **Situación.** No se definió qué segmentos se venden por separado.
2. **Política.** Los vuelos directos (UIO–GYE, UIO–MEC y sus regresos, de lunes a sábado) se venden individualmente. **Galápagos se vende solo por itinerario.** En la BD, cada itinerario dominical guarda los **cuatro** tramos en un documento (`tramos[]` con orden 1 a 4). La aplicación ofrece dos productos derivados, sin crear documentos nuevos:
   - **Ida:** tramos con orden 1–2 (UIO→GYE→GPS).
   - **Regreso:** tramos con orden 3–4 (GPS→GYE→UIO).

   Los vuelos que forman parte de una ida o un regreso **con escala** de un itinerario ACTIVO no se ofrecen como tramos sueltos. Los itinerarios de ida y vuelta directos que también existen en la BD (p. ej. UIO→MEC→UIO) no tienen escala, así que sus vuelos se siguen vendiendo por separado.
3. **Justificación.** Un único canal de venta por vuelo evita duplicar plazas sin bloqueos avanzados. Se adapta a la estructura real de 4 tramos sin modificarla.
4. **Consecuencias.** Pantallas 5, 6, 8, 10 y 12. Colecciones `itinerarios`, `vuelos` y `asignaciones`.
5. **Reglas derivadas.** RG-22: los tramos de Galápagos se reservan solo como ida o regreso completos. RG-23: la reserva exige un asiento libre en **todos** sus tramos y falla completa si alguno no lo tiene, con compensación que libera lo ya asignado.
6. **Restricciones.** Un itinerario INACTIVO o con algún tramo CANCELADO no se vende (DP-10).
7. **Aprobación.** Requiere aprobación.

## DP-10. Conexión en Guayaquil

1. **Situación.** No se validaron los tiempos mínimos de conexión.
2. **Política.** Una conexión es válida si los tramos son consecutivos en `tramos[]`, son del mismo día, el destino del primero es el origen del segundo y hay al menos `ConexionMinimaMinutos` (60) entre la llegada y la siguiente salida. Los horarios de la BD (10:00 → 11:00 y 17:00 → 18:00) cumplen justo ese mínimo.
3. **Justificación.** Es el menor margen razonable que no contradice los horarios existentes.
4. **Consecuencias.** Pantallas 6, 10, 12, 15 y 18. Reemplaza `trg_TramoItinerario_Validar` con `ItinerarioService.ValidarConexionesAsync`. La «cola de revisión» de la versión SQL (que usaba una tabla nueva) se reemplaza por una **consulta**: reservas PENDIENTE o CONFIRMADA con alguna asignación en un vuelo CANCELADO.
5. **Reglas derivadas.** RG-24: continuidad de aeropuerto e intervalo mínimo. RG-25: un itinerario con un tramo cancelado no se vende.
6. **Restricciones.** No se guardan marcas de revisión en la BD.
7. **Aprobación.** Requiere aprobación; el valor es parametrizable.

## DP-11. Configuración física de los asientos

1. **Situación.** No se aprobó la numeración de cabina del Phenom 300E.
2. **Política.** Se usan los siete códigos que ya están en `aeronaves.asientos[]`: 1D, 2D, 2I, 3D, 3I, 4D y 4I (no existe 1I, que es la puerta). El vínculo con la asignación es `numeroAsiento` (1–7).
3. **Justificación.** Coincide con el dibujo de cabina y con la BD.
4. **Consecuencias.** Pantallas 7, 8 y 19.
5. **Reglas derivadas.** RG-26: solo existen esos siete asientos. RG-27: el color de cada asiento lo calcula el servidor a partir de `catalogos.estadoVisual` (DISPONIBLE = verde, RESERVADO = morado, OCUPADO = rojo), con texto además del color.
6. **Restricciones.** RT-01.
7. **Aprobación.** Supuesto de implementación, pendiente de aprobación.

## DP-12. Política de check-in

1. **Situación.** No se definieron la ventana ni la elegibilidad del check-in.
2. **Política.** Abre `CheckInAperturaHoras` (24) antes de la salida y cierra `CheckInCierreMinutos` (60) antes. Son elegibles las asignaciones CONFIRMADA de una reserva CONFIRMADA, validadas con el código de reserva y el número de documento del pasajero. En un itinerario, la ventana se calcula con el primer tramo y el check-in cubre todos los tramos. Se registra en `asignaciones.checkIn = { idSql, fechaRegistro, estado: "COMPLETADO" }` con un `UpdateOneAsync` filtrado por `checkIn = null` (atómico; RG-30).
3. **Justificación.** Una ventana explícita se verifica en el servidor.
4. **Consecuencias.** Pantallas 13, 15 y 16. Reemplaza `trg_CheckIn_Validar` y `UX_CheckIn_Vigente`.
5. **Reglas derivadas.** RG-28, RG-29 y RG-30.
6. **Restricciones.** `idSql` se genera como el máximo existente + 1, para mantener el formato de la BD.
7. **Aprobación.** Requiere aprobación.

## DP-13. Funciones del counter

1. **Situación.** No se definió qué puede hacer un empleado de counter.
2. **Política.** El rol **Counter**, que ya existe en Identity, puede: consultar vuelos y disponibilidad (pantallas 5–7); crear reservas, registrar pasajeros y pagar en nombre del cliente (8–12); consultar y cancelar reservas **PENDIENTE** (13–14); registrar check-in (15); y ver comprobantes (16). **No** administra usuarios, roles, vuelos ni aeronaves (17–21), ni cancela compras pagadas.
3. **Justificación.** Mínimo privilegio.
4. **Consecuencias.** Pantallas 5 a 16 y 20. Se implementa con los permisos por rol (claims `Permission`) que ya existen en `CatalogoPermisos` y con el filtro `AutorizarPermiso`.
5. **Reglas derivadas.** RG-31: cada acción valida el permiso en el servidor. RG-32: el Counter no asigna roles ni modifica la programación.
6. **Restricciones.** La ubicación del counter no se modela.
7. **Aprobación.** Requiere aprobación.

## DP-14. Recuperación y disponibilidad

Sin cambios de fondo: fuera de alcance (Fase 6, Tercer Parcial). Las dos bases a respaldar juntas son ahora `AerolineaCore_Identity` (SQL Server, con `BACKUP DATABASE`) y `AerolineaVIP_MongoBD` (con `mongodump`), porque `reservas.usuarioId` referencia AspNetUsers sin clave foránea. No requiere aprobación en este parcial.

## DP-15. Normativa aplicable

Sin cambios: fuera de alcance. El sistema opera solo como proyecto académico. No requiere aprobación en este parcial.

---

## Tabla resumen

| DP | Política (resumen) | Dónde se aplica en Core | ¿Cambia la BD? |
|---|---|---|---|
| 01 | Aeropuerto único GPS | Dato en `aeropuertos` | No |
| 02 | Una aeronave por vuelo; sin aeronave no se vende | `VueloService` | No |
| 03 | ±30 min y continuidad de aeropuerto | `VueloService` + `appsettings` | No |
| 04 | USD; tarifa por tramo y pasajero, en enteros | `ReservaService` | No |
| 05 | Comprobantes académicos embebidos | `CompraService` | No |
| 06 | Pago simulado; rechaza `0000` | `PagoService` | No |
| 07 | 30 min; expira al consultar | `ReservaService` | No |
| 08 | Cancelación directa con estados existentes | `CancelacionService` | No (se elimina SOLICITUD_CANCELACION) |
| 09 | Galápagos: ida (1–2) o regreso (3–4) | `ItinerarioService` | No |
| 10 | Conexión ≥ 60 min; revisión como consulta | `ItinerarioService` | No |
| 11 | 1D…4I desde `aeronaves.asientos` | Modelos y vistas | No |
| 12 | Ventana 24 h / 60 min; check-in embebido | `CheckInService` | No |
| 13 | Rol Counter limitado | Permisos (claims) | No |
| 14 | Fuera de alcance | — | — |
| 15 | Fuera de alcance | — | — |

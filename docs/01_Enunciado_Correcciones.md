# Enunciado del Proyecto — Segundo Parcial: revisión y correcciones

**Documento revisado:** `ENUNCIADO_PROYECTO_Corregido_SegundoParcial.pdf` (versión 2.0, 51 páginas)
**Referencia técnica:** proyecto `MoldeMVC_Core` (ASP.NET Core 9) y base MongoDB `AerolineaVIP_MongoBD`, tal como existe hoy.
**Criterio:** el enunciado se adapta a las bases de datos reales; las bases **no** se modifican.

Este documento no reemplaza el PDF oficial. Lista los errores, contradicciones y diferencias con la implementación, y da el texto corregido que el grupo adopta como especificación de trabajo. Cada corrección indica la sección afectada.

---

## 1. Resumen de los hallazgos

| # | Sección | Tipo | Problema |
|---|---------|------|----------|
| C-01 | 4.3, 9.3, 11.3.3, RF-005 | Inconsistencia | El cuarto rol se llama «Rol (nuevo)», «Superadministrador / Rol» o «administrador de roles». RF-005 nombra solo tres roles. |
| C-02 | HU-010, MOD-13 | Error | HU-010 pide iniciar sesión con Google; el proyecto usa Microsoft (Entra ID). |
| C-03 | 7.2 | Error | La arquitectura del frontend dice «Razor Pages», pero el proyecto es MVC con vistas Razor. Razor Pages solo se usa en el área Identity. |
| C-04 | 8 (tabla de fases) | Inconsistencia | La tabla está desalineada y deja la Fase 4 en el «Tercer Parcial», contradiciendo el texto («Fases 1 a 5 en el Segundo Parcial»). |
| C-05 | 12 (título), 12.1, 12.7 | Contradicción | Dice «documentación sin código» y que «sustituye la entrega de código fuente», pero 3, 8 y 12.6 exigen implementar y versionar el código. |
| C-06 | 11.3.2, 11.3.3, 11.1.2 | Diferencia con la BD | Lista colecciones separadas (TramoItinerario, ReservaPasajeroVuelo, Pago, CheckIn, Comprobante) que en la BD real están embebidas o tienen otro nombre. No menciona `catalogos` ni `datosEmisor`. |
| C-07 | 11.3.5 | Error | «Una reserva se vincula a un único vuelo» contradice los itinerarios con escala (Galápagos, 4 tramos). |
| C-08 | 11.3.6 | Error | Los índices usan campos que no existen (`fecha`, `rutaId`, `titularId`, `asiento`) y un índice único sobre asiento que bloquearía reutilizar asientos liberados o cancelados. |
| C-09 | 11.3.9 | Contradicción | Prohíbe listas embebidas y repetir datos del aeropuerto en el vuelo; la BD real usa ambas cosas (instantáneas embebidas). |
| C-10 | 9.7 RT-06 | Ambigüedad | «Los datos de identidad no deben replicarse en MongoDB», pero `reservas.usuarioId` guarda el Id de AspNetUsers. |
| C-11 | 22.1 Anexo A | Incompleto | La ruta Galápagos no indica que la escala es GYE ni que la ruta UIO–GYE también opera el domingo. |
| C-12 | 11.3.2, RF-049, 12.5 (9) | Diferencia con la BD (**pendiente**) | Se exige una colección `auditoria` que no existe en la BD. |
| C-13 | 13.2 | Inconsistencia | Dice «tres niveles», pero el parcial solo incluye pruebas unitarias y de integración. Las «pruebas funcionales» se generan como pruebas de integración. |
| C-14 | 12.2 MOD-13 | Desactualizado | «Configuración del proveedor externo en Startup»: en .NET 9 la configuración está en `Program.cs`. |
| C-15 | Todo el documento | Redacción | «pruebas unitarias **e** de integración» debe ser «unitarias **y** de integración». «TramolItinerario» debe ser «TramoItinerario». |
| C-16 | 18 | Incompleto | El apartado 18 solo trata cancelaciones; las demás decisiones pendientes (DP-01 a DP-15) están en el registro del grupo (`02_Registro_Decisiones_Core.md`). |
| C-17 | 7.2 | Menor | «Visual Studio 2022»: el grupo usa Visual Studio Insiders con .NET 9 SDK; ambos son válidos. |
| C-18 | 4.4 y 10.3 | Formato | La tabla de módulos del 4.4 está desalineada (MOD-02 a MOD-13 no corresponden a su descripción). La tabla correcta es la del 10.3. |

---

## 2. Texto corregido por sección

### C-01 · Roles del sistema (4.3, 9.3, 11.3.3, RF-005)

Los roles se crean por código (`Roles/RolesUsuarios.cs`) con estos nombres:

| Rol (código) | Nombre en el enunciado | Responsabilidad |
|---|---|---|
| `Pasajero` | Cliente / Pasajero | Búsqueda, reservas, compras, check-in y comprobantes propios. |
| `Counter` | Empleado de counter | Atención presencial y asistencia autorizada (ver DP-13). |
| `Administrador` | Administrador | Vuelos, aeronaves, rutas, pasajeros, reservas y reportes. |
| `SuperAdmin` | Superadministrador (gestor de roles) | Todo lo anterior, más CRUD de roles, permisos y asignación de roles. |

**RF-005 corregido:** «El sistema debe restringir el acceso a funciones según el rol asignado (Pasajero, Counter, Administrador, SuperAdmin) y los permisos (claims) asociados a cada rol.»

### C-02 · Login federado (HU-010, MOD-13)

**HU-010 corregida:** «Como usuario, quiero iniciar sesión con mi cuenta Microsoft para agilizar el acceso al sistema.»
**MOD-13, Componentes:** «Proveedor externo Microsoft Account (Microsoft Entra ID) configurado en `Program.cs`; páginas `ExternalLogin` del área Identity; ASP.NET Core Identity (SQL Server).» Un usuario que entra por primera vez con Microsoft recibe el rol `Pasajero`; nunca un rol elevado.

### C-03 · Frontend (7.2)

**Arquitectura / Frontend:** «MVC con vistas Razor (.cshtml) · Bootstrap 5 · jQuery · HTML5/CSS3. Las páginas de cuenta (registro, inicio de sesión, recuperación) son Razor Pages del área Identity, y sus validaciones de servidor se implementan en sus archivos `.cshtml.cs`.»

### C-04 · Fases (8)

| Fase | Nombre | Parcial |
|---|---|---|
| 1 | Análisis y levantamiento de requerimientos | Segundo |
| 2 | Diseño del sistema | Segundo |
| 3 | Prototipado y validación | Segundo |
| 4 | Desarrollo del sistema (ASP.NET Core 9, MVC, SQL Server + MongoDB) | Segundo |
| 5 | Pruebas unitarias y de integración (XUnit, generadas con IA) | Segundo |
| 6 | Mantenimiento, despliegue y producción | Tercero |

### C-05 · Fase 4 (12, 12.1, 12.7)

**Título:** «12. Fase 4. Desarrollo del sistema».
**12.1, último párrafo, reemplazar por:** «Esta fase comprende la codificación de la aplicación y su versionamiento en GitHub. Las especificaciones de esta sección sirven de guía y criterio de verificación del código entregado.»
**12.7, último párrafo, reemplazar por:** «La fase se acredita con el código fuente en GitHub, que compila y se conecta a ambas bases, junto con esta documentación.»

### C-06 · Colecciones MongoDB reales (11.1.2, 11.3.2, 11.3.3)

La base operacional es **`AerolineaVIP_MongoBD`**. Tiene 11 colecciones. Las entidades del enunciado se distribuyen así:

| Entidad del enunciado | Dónde vive en MongoDB | Forma |
|---|---|---|
| Aeropuerto | `aeropuertos` | Documento propio. |
| Ruta, Frecuencia | `rutas` | Frecuencias **embebidas** en `rutas.frecuencias[]`. |
| ModeloAeronave, Asiento, Aeronave | `aeronaves` | Modelo embebido en `modelo`; asientos embebidos en `asientos[]`. |
| Vuelo | `vuelos` | Instantánea embebida de `ruta` (con origen y destino), `frecuencia` y `aeronave` (nula si no está asignada). |
| Itinerario, TramoItinerario | `itinerarios` | Tramos **embebidos** en `tramos[]` (orden y `vueloId`). |
| Pasajero | `pasajeros` | Tipo de documento embebido en `tipoDocumento`. |
| Reserva | `reservas` | `usuarioId` = Id de AspNetUsers (referencia, no copia). |
| ReservaPasajeroVuelo | `asignaciones` | Referencias `reservaId`, `pasajeroId` y `vueloId`. |
| CheckIn | `asignaciones.checkIn` | **Embebido** en la asignación (uno por asignación, nulo si no existe). |
| Compra | `compras` | Documento propio, con referencia `reservaId`. |
| Pago | `compras.pagos[]` | **Embebido** (todos los intentos). |
| Comprobante | `compras.comprobantes[]` | **Embebido** (CONFIRMACION, FACTURA, NOTA_CREDITO). |
| Catálogos (estados, tipos, métodos y marcas de pago, moneda) | `catalogos` | Un documento por código, distinguido por `tipo`. |
| Datos del emisor | `datosEmisor` | Documento único. |
| Auditoría | *(no existe — pendiente)* | Ver C-12. |

Todos los documentos conservan `idSql`, el identificador original de SQL Server, para trazabilidad con la primera entrega.

### C-07 · Relaciones (11.3.5)

**Reserva → Vuelo, corregido:** «Una reserva se vincula a uno o más vuelos a través de sus asignaciones (`asignaciones`). Un vuelo directo genera una asignación por pasajero; un itinerario con escala genera una asignación por pasajero y por tramo. Un vuelo admite asignaciones activas hasta la capacidad de su aeronave (7).»
**CheckIn → Asignación:** «El check-in se embebe en la asignación del pasajero en un vuelo.»
**Pago y Comprobante → Compra:** «Se embeben en la compra.»

### C-08 · Índices (11.3.6)

Índices que **ya existen** en la BD y que la aplicación usa:

| Colección | Índice | Uso |
|---|---|---|
| `vuelos` | `{ fechaOperacion: 1 }` | Búsqueda por fecha. |
| `asignaciones` | `{ vueloId: 1 }`, `{ reservaId: 1 }`, `{ pasajeroId: 1 }` | Ocupación, detalle de reserva, historial del pasajero. |
| `reservas` | `{ usuarioId: 1 }` | «Mis reservas». |
| `compras` | `{ reservaId: 1 }` | Compra de una reserva. |
| `pasajeros` | único `{ tipoDocumento.codigo: 1, numeroDocumento: 1 }` | Evita pasajeros duplicados (RF-017). |
| `aeronaves` | único `{ matricula: 1 }` | Matrícula única. |
| `aeropuertos` | único `{ codigoIATA: 1 }` | Código IATA único. |
| `itinerarios` | único `{ referencia: 1 }` | Referencia única. |
| `catalogos` | único `{ tipo: 1, codigo: 1 }` | Códigos de catálogo únicos. |

El índice único de asiento por vuelo **no existe** y **no se crea**, porque modificaría la base de datos. Si algún día se crea, debe ser **parcial**: `{ vueloId: 1, numeroAsiento: 1 }` limitado a `estado ∈ {PENDIENTE, CONFIRMADA}`, porque las asignaciones CANCELADA o LIBERADA conservan su número de asiento.

**Implementación (solo código, asíncrona):** el control de concurrencia (RF-050, 11.3.8) se hace sin índices:
1. `CandadoVueloService` (singleton) mantiene un `SemaphoreSlim` por vuelo; toda reserva entra con `await WaitAsync()`, de modo que las solicitudes del mismo vuelo se atienden una a la vez sin bloquear hilos.
2. Dentro del candado se vuelve a leer la ocupación (verificación doble), se valida capacidad (7) y asiento libre, y se escribe.
3. Tras escribir se cuenta de nuevo; si hubiera choque, la asignación nueva pasa a LIBERADA (compensación) y el usuario recibe «el asiento ya no está disponible».
4. Pagos y check-in usan escrituras condicionales (`UpdateOneAsync` filtrando por estado) para evitar duplicados.

**Limitación conocida:** el candado vive en memoria del proceso. Es suficiente para una aplicación monolítica en una sola instancia; si en la Fase 6 se despliegan varias instancias, se necesitaría el índice parcial descrito arriba (eso sí modificaría la BD).

### C-09 · Modelo documental (11.3.9)

Sustituir 11.3.9 por: «El modelo aplica **embebido** para las partes que solo existen dentro de su documento padre (frecuencias, asientos, tramos, pagos, comprobantes, check-in) y **referencias por ObjectId** entre entidades independientes (reserva, pasajero, vuelo, compra). Los vuelos guardan una **instantánea** de la ruta, la frecuencia y la aeronave, válida al programarse el vuelo. La instantánea evita lecturas adicionales en la búsqueda y conserva el historial aunque la ruta cambie después. La fuente de verdad de rutas y aeronaves siguen siendo sus colecciones.»

### C-10 · Identidad (RT-06)

**RT-06 corregida:** «Los datos de identidad (credenciales, roles, claims) se gestionan solo en SQL Server. MongoDB puede guardar el **Id** de un usuario (`reservas.usuarioId`) como referencia, sin copiar sus credenciales ni roles.»

### C-11 · Anexo A — Rutas reales

| Ruta | Días y horarios (salida–llegada) | Tarifa de ejemplo |
|---|---|---|
| UIO → GYE | Ma, Ju, Sá (09:00–10:00 y 19:00–20:00); Do (09:00–10:00) | 450 USD |
| GYE → UIO | Ma, Ju, Sá (14:00–15:00); Do (18:00–19:00) | 450 USD |
| UIO → MEC | Lu, Mi, Vi (09:00–10:00 y 19:00–20:00) | 450 USD |
| MEC → UIO | Lu, Mi, Vi (14:00–15:00) | 450 USD |
| GYE → GPS | Do (11:00–13:00) | 650 USD |
| GPS → GYE | Do (15:00–17:00) | 650 USD |

El itinerario dominical a Galápagos tiene cuatro tramos: UIO→GYE, GYE→GPS, GPS→GYE y GYE→UIO. Cada conexión en Guayaquil deja 60 minutos.

### C-12 · Auditoría (11.3.2, RF-049, 12.5)

La BD no tiene una colección de auditoría. Crearla modifica la base de datos, así que **queda PENDIENTE** por decisión del grupo.

**Implementación actual:** las operaciones críticas (reservar, pagar, cancelar, check-in, asignar aeronave, cambiar roles) se registran con `ILogger` mediante el servicio `IAuditoriaService`, con los campos `{ fecha, usuario, operacion, entidad, entidadId, resultado }` y sin datos sensibles (RNF-018). RF-049 y CP-032 quedan como **implementación parcial**. Cuando se apruebe la colección `auditoria`, basta con cambiar la implementación del servicio; ningún controlador cambia.

### C-13 · Pruebas (13.2)

**13.2 corregido:** «Dos niveles: (1) pruebas unitarias de las reglas de negocio de los servicios de dominio, que no dependen de MongoDB; (2) pruebas de integración de los flujos de búsqueda, reserva, compra, pago, cancelación y check-in contra una base MongoDB de prueba. Ambas se generan con IA usando XUnit. La revisión de interfaz y responsividad (13.4) es manual.»

---

## 3. Diferencias de datos que la aplicación debe tolerar

Estas diferencias no son errores del enunciado. Describen cómo está la BD real, y el código debe adaptarse a ellas:

1. Los importes (`tarifaReferencial`, `importe`, `importeTramo`, `pagos[].importe`) se guardan como **enteros (Int32)**. La aplicación debe leerlos y escribirlos con ese mismo tipo, para no mezclar tipos en una colección.
2. Las horas de frecuencia son cadenas `"HH:mm:ss"`.
3. Las fechas se guardan en UTC. `fechaOperacion` representa la fecha local del vuelo (hora 00:00).
4. Algunas reservas históricas tienen `fechaExpiracion` = creación + 24 h. La política vigente (DP-07, 30 min) se aplica solo a reservas nuevas.
5. Los itinerarios de Galápagos guardan los **cuatro** tramos (ida y regreso) en un solo documento (ver DP-09).
6. La base `AerolineaVIP` (estructura plana copiada de SQL) también existe en el servidor, pero la aplicación **no** la usa.

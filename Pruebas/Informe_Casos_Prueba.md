# Informe de casos de prueba — Fase 5 (Segundo Parcial)

**Proyecto:** Desarrollo integral de un sistema web monolítico para la compra, reserva y administración de pasajes de una aerolínea VIP  
**Entrega:** Segunda Entrega — Segundo Parcial  
**Fecha de ejecución:** 04/12/2026 17:42:52 (duración 16 s)  
**Archivo de resultados:** `Pruebas/AerolineaVIP.Pruebas/TestResults/Resultados_Fase5.trx`

## 1. Objetivo y alcance

Verificar con pruebas unitarias y funcionales generadas con IA (framework **XUnit**) que las reglas de negocio del apartado 15 y las políticas DP-01 a DP-15 están implementadas y activas en el servidor, siguiendo los casos de prueba de la sección 13.7 del enunciado. Según las instrucciones, esta fase **solo documenta** los resultados (verde/rojo); los defectos encontrados no se corrigen en esta entrega.

| Tipo de prueba | Casos | Cómo se ejecuta |
|---|---|---|
| Unitarias conceptuales | PU-01 a PU-08 | XUnit, sin base de datos (reglas aisladas) |
| Funcionales | 29 casos CP de la sección 13.7 | XUnit contra los servicios del sistema con MongoDB real (base temporal por prueba) |
| Interfaz, responsividad y respaldo | CP-029, CP-030, CP-031 | Manual, con capturas de pantalla |

## 2. Entorno de pruebas

| Elemento | Valor |
|---|---|
| Framework de pruebas | XUnit 2.9.3 · xunit.runner.visualstudio 3.1.4 · Microsoft.NET.Test.Sdk 17.14.1 |
| Plataforma | .NET 9.0 · ASP.NET Core 9.0 (MVC) |
| Proyecto de pruebas | `Pruebas/AerolineaVIP.Pruebas` (referencia a `MoldeMVC_Core`) |
| Datos operacionales | MongoDB local — base temporal `AerolineaVIP_Pruebas_<id>` creada y eliminada en cada prueba (la base real no se modifica) |
| Identidad | ASP.NET Core Identity con EF Core InMemory (mismo inicializador `RolesUsuarios` del sistema) |
| Políticas DP | Valores de `appsettings.json` → sección `Politicas` (retención 30 min, conexión 60 min, check-in 24 h / 60 min, cancelación 24 h / 48 h / 50 %) |
| Datos de prueba (13.7.1) | AV-01, AV-02, AV-03 (Embraer Phenom 300E, 7 asientos) + AV-04 NO_DISPONIBLE; ruta Guayaquil (mar/jue/sáb); ruta Manta (lun/mié/vie); Galápagos (4 tramos dominicales); pasajeros ficticios con cédulas de prueba válidas; semana simulada 01/03/2027 – 07/03/2027 |

## 3. Resumen de resultados

| Indicador | Valor |
|---|---|
| Ejecuciones XUnit (métodos + filas de Theory) | **85** |
| Aprobadas (verde) | **85** |
| Rechazadas (rojo) | **0** |
| Pruebas unitarias PU aprobadas | 8 de 8 |
| Casos CP automatizados aprobados | 29 de 29 |
| Casos de prioridad **Crítica** automatizados en verde | **18 de 18** |
| Casos manuales pendientes de evidencia | CP-029, CP-030, CP-031 (CP-031 es Crítica) |

**Conclusión:** todos los casos automatizados, incluidos todos los de prioridad Crítica, están en **verde**. Las pruebas no detectaron defectos en las reglas de negocio verificadas. Para que la entrega quede completa falta la evidencia de los casos manuales (en especial CP-031, que es Crítica).

## 4. Pruebas unitarias conceptuales (PU-01 a PU-08)

Archivo: `Pruebas/AerolineaVIP.Pruebas/Unitarias/PU_ReglasNegocioTests.cs`

| ID | Regla | Ref. | Qué se verificó | Ejecuciones | Resultado | Causa si es rojo |
|---|---|---|---|---|---|---|
| PU-01 | Límite de siete asientos | RT-01, RF-017 | La capacidad efectiva nunca supera 7 (aeronave de 9 → 7); una reserva con 8 pasajeros se rechaza; un vuelo sin aeronave tiene capacidad 0. | 5 | ✅ Aprobado (5/5) | — |
| PU-02 | Validación de itinerario | DP-09 | Un itinerario de 4 tramos se divide en ida (orden 1-2) y regreso (3-4); UIO→GYE→GPS es viaje con escala y UIO→MEC→UIO no. | 2 | ✅ Aprobado (2/2) | — |
| PU-03 | Continuidad de tramos | DP-10, RG-25 | Conexión válida (mismo día, mismo aeropuerto, ≥ 60 min); se rechazan aeropuerto discontinuo, conexión de 30 min, días distintos y tramo cancelado. | 4 | ✅ Aprobado (4/4) | — |
| PU-04 | Estado de reserva / asiento | DP-11, RG-27 | Sin asignación = DISPONIBLE, PENDIENTE = RESERVADO, CONFIRMADA = OCUPADO; solo PENDIENTE/CONFIRMADA ocupan inventario; solo PROGRAMADO/CONFIRMADO se venden. | 4 | ✅ Aprobado (4/4) | — |
| PU-05 | Día de operación | RF-011 | Conversión de fecha a día de operación (1 = lunes … 7 = domingo). | 4 | ✅ Aprobado (4/4) | — |
| PU-06 | Ventana de check-in | DP-12 | Abre 24 h antes y cierra 60 min antes de la salida del primer tramo. | 1 | ✅ Aprobado (1/1) | — |
| PU-07 | Datos del pasajero: cédula | RF-024 | Cédula ecuatoriana con módulo 10: válida, dígito verificador incorrecto, provincia inexistente, longitud, letras y vacía. | 7 | ✅ Aprobado (7/7) | — |
| PU-08 | Horario y concurrencia | RF-050 | Llegada después de medianoche pasa al día siguiente; el candado por vuelo atiende una reserva a la vez y no bloquea otros vuelos. | 2 | ✅ Aprobado (2/2) | — |

## 5. Casos de prueba del enunciado (sección 13.7)

| ID | Req. | Escenario | Prioridad | Qué se verificó | Resultado | Causa si es rojo |
|---|---|---|---|---|---|---|
| CP-001 | RF-001 | Registro válido | **Crítica** | Alta de cuenta con rol público Pasajero; los 4 roles se crean por código; el registro público no ofrece SuperAdmin/Administrador/Counter; contraseña débil rechazada. | ✅ Aprobado (3/3) | — |
| CP-002 | RF-002 | Inicio de sesión válido | **Crítica** | SuperAdmin, Administrador y Counter inician sesión con sus credenciales semilla y tienen su rol. | ✅ Aprobado (3/3) | — |
| CP-003 | RF-002, RF-005 | Credenciales incorrectas | **Crítica** | Contraseña incorrecta: acceso negado y se incrementa el contador de intentos fallidos; usuario inexistente no se encuentra. | ✅ Aprobado (1/1) | — |
| CP-004 | RF-005 | Acceso administrativo indebido | **Crítica** | Pasajero y Counter no cumplen «SoloAdministrativos»; Administrador no cumple «SoloSuperAdmin»; 8 controladores administrativos exigen la política correcta. | ✅ Aprobado (9/9) | — |
| CP-005 | RF-009 | Búsqueda por origen, destino y fecha | Alta | UIO→GYE el martes devuelve el vuelo directo con 7 asientos y tarifa $150; sin resultados en fecha sin vuelo, vuelo sin aeronave u 8 pasajeros. | ✅ Aprobado (2/2) | — |
| CP-006 | RF-011 | Día de operación no válido | **Crítica** | Un vuelo de frecuencia de martes programado en miércoles se rechaza y no se inserta. | ✅ Aprobado (1/1) | — |
| CP-007 | RF-010, RF-012 | Verificación de horarios | Alta | Salida/llegada calculadas correctamente (directo e itinerario); un vuelo que ya salió no se ofrece ni se vende. | ✅ Aprobado (1/1) | — |
| CP-008 | RF-013, RF-052 | Viaje a Galápagos con escala | **Crítica** | Se ofrece ida UIO→GYE→GPS ($400) y regreso GPS→GYE→UIO; un tramo suelto se rechaza; la ida completa se reserva (2 pasajeros × 2 tramos, $800). | ✅ Aprobado (2/2) | — |
| CP-009 | RF-017 | Límite de siete asientos | **Crítica** | Con 7 pasajeros confirmados en el vuelo, un octavo se rechaza y el vuelo deja de ofrecerse. | ✅ Aprobado (1/1) | — |
| CP-010 | RF-018, RF-019 | Asignación de aeronave | **Crítica** | Se asigna AV-02 disponible copiando su instantánea; AV-01 con cruce de horario (márgenes DP-03) se rechaza. | ✅ Aprobado (2/2) | — |
| CP-011 | RF-020, RF-047 | Aeronave no disponible | **Crítica** | AV-04 NO_DISPONIBLE no se asigna; su vuelo no aparece en la búsqueda ni se puede reservar. | ✅ Aprobado (1/1) | — |
| CP-012 | RF-021, RF-022 | Asiento ya ocupado | **Crítica** | Un segundo cliente no puede tomar el asiento 3 ya reservado; el mapa muestra OCUPADO / RESERVADO / DISPONIBLE. | ✅ Aprobado (2/2) | — |
| CP-013 | RF-050 | Solicitudes concurrentes | **Crítica** | 5 clientes piden el mismo asiento en paralelo: solo 1 reserva se registra; no hay sobreventa. | ✅ Aprobado (1/1) | — |
| CP-014 | RF-024 | Datos obligatorios del pasajero | Alta | Data Annotations rechazan formulario vacío y correo inválido; el servidor rechaza cédula inválida y nombres con números. | ✅ Aprobado (2/2) | — |
| CP-015 | RF-025, RF-026 | Creación de reserva | **Crítica** | Reserva PENDIENTE con código RV########, retención de 30 min, asignaciones PENDIENTE, compra PENDIENTE $300 y comprobante CNF; al vencer pasa a EXPIRADA y libera asientos. | ✅ Aprobado (2/2) | — |
| CP-016 | RF-027 | Consulta de reservas propias | Alta | Un cliente solo ve sus reservas y no puede abrir la de otro; el counter ve todas. | ✅ Aprobado (1/1) | — |
| CP-017 | RF-029, RF-030 | Compra con pago aprobado | **Crítica** | Reserva y asientos CONFIRMADA, compra PAGADA, pago simulado APROBADO con solo los 4 últimos dígitos, comprobante ACAD. | ✅ Aprobado (1/1) | — |
| CP-018 | RF-030 | Pago rechazado | **Crítica** | Tarjeta terminada en 0000: pago RECHAZADO, reserva sigue PENDIENTE, sin comprobante de venta, reintento posible; reserva vencida no se cobra. | ✅ Aprobado (2/2) | — |
| CP-019 | RF-032 | Cancelación | Alta | Pendiente: sin penalización y libera asientos. Pagada > 48 h: 100 % + nota de crédito y pago REVERSADO. 24-48 h: 50 %. < 24 h: rechazada. | ✅ Aprobado (3/3) | — |
| CP-020 | RF-035, RF-036 | Check-in válido | Alta | Reserva pagada, documento del pasajero y dentro de la ventana: check-in COMPLETADO; un segundo intento no duplica. | ✅ Aprobado (1/1) | — |
| CP-021 | RF-035, RF-036 | Check-in no autorizado | **Crítica** | Se rechaza: reserva sin pagar, reserva de otro cliente, documento ajeno, antes de la apertura y después del cierre; con check-in ya no se cancela. | ✅ Aprobado (2/2) | — |
| CP-022 | RF-031, RF-033 | Consulta de comprobante | Alta | El titular ve CNF-000001 y ACAD-000001; otro cliente no ve nada; no se emite comprobante de venta sin pago aprobado. | ✅ Aprobado (2/2) | — |
| CP-023 | RF-038, RF-039 | Asistencia desde counter | Alta | El counter paga, cancela una reserva pendiente y hace el check-in de un cliente; no puede cancelar una compra pagada (DP-13). | ✅ Aprobado (2/2) | — |
| CP-024 | RF-043, RF-044 | Gestión administrativa | Alta | Crear, actualizar estado y eliminar un vuelo; un vuelo duplicado (misma frecuencia y fecha) se rechaza. | ✅ Aprobado (1/1) | — |
| CP-025 | RF-045, RF-046 | Reporte de ocupación | Media | Reporte por vuelo: capacidad 7, 2 confirmados, 1 reservado, 43 %, ingresos $300; 1 compra pagada. | ✅ Aprobado (1/1) | — |
| CP-026 | RF-048 | Integridad referencial | **Crítica** | No se elimina un vuelo con asientos asignados ni un vuelo que es tramo de un itinerario. | ✅ Aprobado (1/1) | — |
| CP-027 | RF-051 | Validación en servidor | **Crítica** | Data Annotations del pago; el servidor valida longitud de tarjeta y CVV según la marca, vencimiento y nombre del titular. | ✅ Aprobado (2/2) | — |
| CP-028 | RF-034 | Solicitud repetida | **Crítica** | Pagar dos veces no genera segundo cobro; 3 pagos simultáneos aprueban uno solo; el mismo titular no reserva dos veces el mismo vuelo. | ✅ Aprobado (3/3) | — |
| CP-029 | RNF-009 | Diseño adaptable | Alta | Prueba manual de interfaz/respaldo (ver sección 7). | ⏳ Pendiente (manual) |  |
| CP-030 | RNF-017 | Accesibilidad básica | Media | Prueba manual de interfaz/respaldo (ver sección 7). | ⏳ Pendiente (manual) |  |
| CP-031 | RNF-013 | Restauración de respaldo | **Crítica** | Prueba manual de interfaz/respaldo (ver sección 7). | ⏳ Pendiente (manual) |  |
| CP-032 | RF-049 | Trazabilidad | Alta | Crear reserva, pagar y cancelar quedan registrados en auditoría con usuario y resultado, sin el número de tarjeta. | ✅ Aprobado (1/1) | — |

### Detalle por caso (métodos XUnit y tiempo)

| ID | Métodos XUnit | Tiempo total |
|---|---|---|
| PU-01 | `PU_ReglasNegocioTests.PU01_CapacidadMaximaSieteAsientos`, `PU_ReglasNegocioTests.PU01_ReservaConOchoPasajerosSeRechaza`, `PU_ReglasNegocioTests.PU01_VueloSinAeronaveCapacidadCero` | 0.04 s |
| PU-02 | `PU_ReglasNegocioTests.PU02_DeteccionDeViajeConEscala`, `PU_ReglasNegocioTests.PU02_ItinerarioCuatroTramosSeDivideEnIdaYRegreso` | 0.00 s |
| PU-03 | `PU_ReglasNegocioTests.PU03_AeropuertoDiscontinuoSeRechaza`, `PU_ReglasNegocioTests.PU03_ConexionCortaSeRechaza`, `PU_ReglasNegocioTests.PU03_ConexionValida`, `PU_ReglasNegocioTests.PU03_DiasDistintosOCanceladoSeRechaza` | 0.29 s |
| PU-04 | `PU_ReglasNegocioTests.PU04_EstadoVisualDelAsiento`, `PU_ReglasNegocioTests.PU04_EstadosQueOcupanYVendibles` | 0.02 s |
| PU-05 | `PU_ReglasNegocioTests.PU05_DiaSemanaDeOperacion` | 0.00 s |
| PU-06 | `PU_ReglasNegocioTests.PU06_VentanaDeCheckIn` | 0.00 s |
| PU-07 | `PU_ReglasNegocioTests.PU07_CedulaEcuatoriana`, `PU_ReglasNegocioTests.PU07_CedulasDePruebaValidas` | 0.02 s |
| PU-08 | `PU_ReglasNegocioTests.PU08_CandadoPorVueloSerializaReservas`, `PU_ReglasNegocioTests.PU08_LlegadaDespuesDeMedianoche` | 0.11 s |
| CP-001 | `CP01_IdentidadTests.CP001_PasswordDebilSeRechaza`, `CP01_IdentidadTests.CP001_RegistroValido`, `CP01_IdentidadTests.CP001_RolesPorCodigoYRegistroSinRolesElevados` | 1.21 s |
| CP-002 | `CP01_IdentidadTests.CP002_InicioSesionValido` | 1.93 s |
| CP-003 | `CP01_IdentidadTests.CP003_CredencialesIncorrectas` | 0.62 s |
| CP-004 | `CP01_IdentidadTests.CP004_AccesoAdministrativoIndebido`, `CP01_IdentidadTests.CP004_ControladoresProtegidos` | 2.06 s |
| CP-005 | `CP02_BusquedaYVuelosTests.CP005_BusquedaPorOrigenDestinoFecha`, `CP02_BusquedaYVuelosTests.CP005_BusquedaSinResultados` | 1.74 s |
| CP-006 | `CP02_BusquedaYVuelosTests.CP006_DiaDeOperacionNoValido` | 0.80 s |
| CP-007 | `CP02_BusquedaYVuelosTests.CP007_VerificacionDeHorarios` | 1.08 s |
| CP-008 | `CP02_BusquedaYVuelosTests.CP008_GalapagosSeOfreceComoViajeConEscala`, `CP02_BusquedaYVuelosTests.CP008_GalapagosSoloSeReservaCompleto` | 3.37 s |
| CP-009 | `CP03_ReservasTests.CP009_LimiteDeSieteAsientos` | 1.24 s |
| CP-010 | `CP02_BusquedaYVuelosTests.CP010_AeronaveConCruceDeHorarioSeRechaza`, `CP02_BusquedaYVuelosTests.CP010_AsignacionDeAeronaveValida` | 1.96 s |
| CP-011 | `CP02_BusquedaYVuelosTests.CP011_AeronaveNoDisponible` | 1.06 s |
| CP-012 | `CP03_ReservasTests.CP012_AsientoYaOcupado`, `CP03_ReservasTests.CP012_MapaDeAsientosConColores` | 2.90 s |
| CP-013 | `CP03_ReservasTests.CP013_SolicitudesConcurrentes` | 1.54 s |
| CP-014 | `CP03_ReservasTests.CP014_DatosDelPasajeroValidadosEnServidor`, `CP03_ReservasTests.CP014_DatosObligatoriosDataAnnotations` | 1.90 s |
| CP-015 | `CP03_ReservasTests.CP015_CreacionDeReserva`, `CP03_ReservasTests.CP015_ReservaExpiraYLiberaAsientos` | 2.91 s |
| CP-016 | `CP03_ReservasTests.CP016_ConsultaDeReservasPropias` | 1.47 s |
| CP-017 | `CP04_ComprasYPagosTests.CP017_CompraConPagoAprobado` | 1.51 s |
| CP-018 | `CP04_ComprasYPagosTests.CP018_PagoDeReservaVencida`, `CP04_ComprasYPagosTests.CP018_PagoRechazado` | 4.16 s |
| CP-019 | `CP05_CancelacionCheckInCounterTests.CP019_CancelacionDeReservaPendiente`, `CP05_CancelacionCheckInCounterTests.CP019_CancelacionPagadaReembolsoCompleto`, `CP05_CancelacionCheckInCounterTests.CP019_CancelacionPagadaSegunAnticipacion` | 5.81 s |
| CP-020 | `CP05_CancelacionCheckInCounterTests.CP020_CheckInValido` | 1.43 s |
| CP-021 | `CP05_CancelacionCheckInCounterTests.CP021_CheckInNoAutorizado`, `CP05_CancelacionCheckInCounterTests.CP021_NoSeCancelaConCheckIn` | 1.96 s |
| CP-022 | `CP04_ComprasYPagosTests.CP022_ConsultaDeComprobante`, `CP04_ComprasYPagosTests.CP022_SinComprobanteDeVentaSinPago` | 2.32 s |
| CP-023 | `CP05_CancelacionCheckInCounterTests.CP023_AsistenciaDesdeCounter`, `CP05_CancelacionCheckInCounterTests.CP023_CounterNoCancelaCompraPagada` | 3.17 s |
| CP-024 | `CP02_BusquedaYVuelosTests.CP024_GestionAdministrativaDeVuelos` | 1.03 s |
| CP-025 | `CP05_CancelacionCheckInCounterTests.CP025_ReporteDeOcupacion` | 0.78 s |
| CP-026 | `CP02_BusquedaYVuelosTests.CP026_IntegridadReferencial` | 1.47 s |
| CP-027 | `CP04_ComprasYPagosTests.CP027_DataAnnotationsDelPago`, `CP04_ComprasYPagosTests.CP027_ValidacionDelPagoEnServidor` | 0.93 s |
| CP-028 | `CP04_ComprasYPagosTests.CP028_PagoRepetidoNoCobraDosVeces`, `CP04_ComprasYPagosTests.CP028_PagosSimultaneosUnSoloCobro`, `CP04_ComprasYPagosTests.CP028_ReservaRepetidaDelMismoTitular` | 4.23 s |
| CP-032 | `CP05_CancelacionCheckInCounterTests.CP032_Trazabilidad` | 1.48 s |

## 6. Defectos y observaciones

No se registraron casos rechazados en la ejecución automatizada.

Observaciones (no son fallos de prueba; se documentan y, según las instrucciones, no se corrigen en esta fase):

1. **CP-032 / RF-049 — implementación parcial:** la auditoría se registra en el log de la aplicación (`IAuditoriaService`), no en una colección `auditoria` de MongoDB, porque la base no se modifica (ver `docs/01_Enunciado_Correcciones.md`). La prueba verifica el registro mediante una auditoría en memoria.
2. **MOD-13 — login federado:** el botón de Microsoft solo aparece si el secreto está configurado con `dotnet user-secrets set "MicrosoftSecretId" "<valor>"`. No se cubre con XUnit (requiere el proveedor externo).
3. **Alcance de CP-001 a CP-004:** se prueban con Identity sobre EF Core InMemory y las mismas políticas de `Program.cs`; las páginas Razor de Login/Register no se ejecutan por HTTP en estas pruebas.
4. **CP-029, CP-030 y CP-031** requieren ejecución manual (sección 7). Hasta adjuntar su evidencia, figuran como pendientes.

## 7. Casos manuales

| ID | Pasos | Resultado esperado | Resultado | Evidencia |
|---|---|---|---|---|
| CP-029 Diseño adaptable | F12 → «Toggle device toolbar»; revisar Inicio, Búsqueda, Asientos, Pago y Panel admin en 1366 px, iPad (768 px) e iPhone 12 (390 px). | Sin desplazamiento horizontal; menú colapsable; mapa de asientos legible. | ⏳ | `Evidencias/CP029_*.png` |
| CP-030 Accesibilidad básica | Recorrer el flujo solo con teclado (Tab/Enter); revisar etiquetas y mensajes de error; Lighthouse → Accessibility. | Foco visible, `<label>` en cada campo, estados del asiento con texto además del color. | ⏳ | `Evidencias/CP030_*.png` |
| CP-031 Restauración de respaldo | `mongodump --db AerolineaVIP_MongoBD --out respaldo` → borrar una reserva de prueba → `mongorestore --db AerolineaVIP_MongoBD --drop respaldo/AerolineaVIP_MongoBD`; `BACKUP DATABASE` / `RESTORE DATABASE` de `AerolineaCore_Identity`. | La reserva vuelve a aparecer y el login sigue funcionando. | ⏳ | `Evidencias/CP031_*.png` |

Al terminar cada caso manual, cambie ⏳ por ✅ o ❌ (con la causa).

## 8. Evidencias de ejecución (capturas)

**Figura 1.** Explorador de pruebas de Visual Studio: 85 pruebas, 85 correctas, 0 con error (duración total 34,6 s).
![Figura 1](Evidencias/01_explorador_pruebas_resumen.png)

**Figura 2.** Consola `dotnet test` (verbosity normal): pruebas unitarias PU-01 a PU-08 en estado «Correctas».
![Figura 2](Evidencias/02_unitarias_PU.png)

**Figura 3.** Consola `dotnet test`: casos funcionales CP (parte 1) — CP-001, CP-002, CP-004, CP-005, CP-008, CP-009, CP-011, CP-014, CP-016 a CP-019, CP-027, CP-028, CP-032.
![Figura 3](Evidencias/03_CP_cancelacion_checkin_counter.png)

**Figura 4.** Consola `dotnet test`: casos funcionales CP (parte 2) — CP-001, CP-003, CP-006, CP-007, CP-008, CP-010, CP-012 a CP-015, CP-017 a CP-028.
![Figura 4](Evidencias/04_CP.png)

**Figura 5.** Ejecución de un caso crítico aislado (`--filter "DisplayName~CP-013"`: 1 correcto) y ejecución completa con informe TRX (`Resultados_Fase5.trx`): total 85, con errores 0, correcto 85.
![Figura 5](Evidencias/08_consola_dotnet_test.png)

## 9. Cómo reproducir

```powershell
# MongoDB iniciado en localhost:27017
dotnet test Pruebas/AerolineaVIP.Pruebas --logger "console;verbosity=normal"
dotnet test Pruebas/AerolineaVIP.Pruebas --logger "trx;LogFileName=Resultados_Fase5.trx"
```

Guía completa: `Pruebas/README.md` · Matriz: `Pruebas/Matriz_Casos_Prueba.md`.

## Anexos

### Anexo A. Ubicación de la lógica de negocio

La lógica de negocio del sistema está concentrada en la capa de servicios, en la carpeta `MoldeMVC_Core/Services/`. Los servicios se registran con inyección de dependencias en `Program.cs`. Los controladores solo coordinan: reciben los datos del formulario, llaman al servicio que corresponde y muestran el resultado, que se devuelve en un objeto `ResultadoOperacion`.

| Servicio | Responsabilidad (reglas de negocio) |
|---|---|
| `ReservaService` | Crea reservas (`CrearAsync`): valida pasajeros, disponibilidad y bloquea el vuelo para evitar sobreventa. También lista las reservas y verifica si el usuario puede verlas. |
| `PagoService` | Valida los datos de pago y registra el pago (`PagarAsync`), lo que genera la `Compra`. |
| `CancelacionService` | Evalúa si una reserva se puede cancelar (`EvaluarAsync`) según plazos y si la operación la hace el counter o el cliente, y la cancela. |
| `CheckInService` | Registra el check-in con el código de reserva y el documento del pasajero. |
| `DisponibilidadService` | Hace expirar las reservas vencidas, arma el mapa de asientos e indica por qué un vuelo no se puede vender. |
| `VueloService` | Valida y arma los vuelos, revisa choques de horario de la aeronave y genera vuelos en bloque para un rango de fechas. |
| `ItinerarioService` | Valida productos de viaje y conexiones entre tramos, y busca itinerarios. |
| `BusquedaService` | Búsqueda de vuelos por origen, destino, fecha y número de pasajeros. |
| `PasajeroService` | Valida los pasajeros (incluye `CedulaEcuatoriana`, que valida la cédula) y los busca o crea. |
| `ComprobanteService` | Emite los comprobantes de la compra. |
| `SecuenciaService` | Genera los números de secuencia y los códigos. |
| `ConsultaReservasService` | Arma el detalle y el resumen de las reservas y la lista de comprobantes. |
| `ServicioPermisos` | Revisa si el usuario tiene permiso por módulo y acción. |
| `Infraestructura` | Piezas de apoyo: `PoliticasOptions` (reglas configurables, sección `Politicas` del appsettings), `ResultadoOperacion`, reloj (`IRelojOperacion`), auditoría y `CandadoVueloService`, que bloquea un vuelo mientras se procesa una operación. |

Además, hay reglas más pequeñas en `MoldeMVC_Core/Models/`, escritas como clases parciales (`partial`):

- Archivos `*_Calculos.cs` (`Vuelo_Calculos`, `Pasajero_Calculos`, `Colecciones_Calculos`): valores calculados, como `CodigoVuelo`, `Precio` y `AsientosOcupados`.
- Archivos `*_Validaciones.cs` (`Vuelo_Validaciones`, `DatosPago_Validaciones`, `CheckInForm_Validaciones`, etc.): validaciones de cada campo con DataAnnotations.
- Autorización: `Filters/AutorizarPermisoAttribute.cs` junto con `Roles/CatalogoPermisos.cs`. Cuentas: `Areas/Identity/Pages/Account/ValidacionesCuenta.cs`.

Como la lógica está en los servicios y no en los controladores, las pruebas XUnit de este informe pueden probar los servicios directamente.

### Anexo B. Scripts de las vistas movidos a wwwroot/js

Se revisaron todas las vistas `.cshtml`. Las cuatro que tenían bloques `<script>` con código dentro se modificaron: el código pasó a un archivo propio en `wwwroot/js` y en la vista quedó solo la referencia `<script src="~/js/...js" asp-append-version="true"></script>`, en el mismo lugar donde estaba el bloque.

| Vista | Archivo en wwwroot/js | Función del script |
|---|---|---|
| `Views/Catalogos/_Form.cshtml` | `catalogos-form.js` | Muestra los campos de la marca solo si el tipo es "Marca de tarjeta". |
| `Views/Reservas/Asientos.cshtml` | `reservas-asientos.js` | Permite elegir solo un asiento por pasajero en cada tramo. |
| `Views/Reservas/Pagar.cshtml` | `reservas-pagar.js` | Abre la ventana de confirmación del pago y evita que se pague dos veces. |
| `Views/Reservas/Revisar.cshtml` | `reservas-revisar.js` | Exige aceptar las condiciones y evita que la reserva se envíe dos veces. |

Un archivo `.js` no puede leer variables de Razor, así que en dos casos los valores se pasan con atributos `data-*`:

- En `_Form.cshtml`, el select `#tipoCatalogo` tiene `data-tipo-marca="@TiposCatalogo.MarcaTarjeta"`.
- En `Asientos.cshtml`, el formulario `#formAsientos` tiene `data-max-asientos="@Model.Pasajeros"`.

Cada script comprueba primero que los elementos que usa estén en la página; si no están, no hace nada. Las vistas `_Layout.cshtml` y `_ValidationScriptsPartial.cshtml` ya cargaban archivos externos y no se cambiaron. El proyecto compila sin errores ni advertencias después del cambio.

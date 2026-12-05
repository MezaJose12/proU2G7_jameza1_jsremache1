# Matriz de casos de prueba — Fase 5 (Segundo Parcial)

Proyecto: Sistema web monolítico para la compra, reserva y administración de pasajes de una aerolínea VIP
Framework: **XUnit** (.NET 9) · Proyecto: `Pruebas/AerolineaVIP.Pruebas`

**Cómo llenar la columna «Resultado»:** después de ejecutar las pruebas (ver `README.md`), marque
✅ Aprobado (verde) o ❌ Rechazado (rojo). Si es rojo, escriba la causa (mensaje del test runner).
Según las instrucciones, **los errores se documentan, no se corrigen** en esta entrega.

Datos de prueba (enunciado 13.7.1): AV-01, AV-02, AV-03 (Embraer Phenom 300E, 7 asientos) + AV-04 NO_DISPONIBLE;
ruta Guayaquil (mar/jue/sáb), ruta Manta (lun/mié/vie), ruta Galápagos (4 tramos dominicales);
pasajeros ficticios con cédulas de prueba válidas. Semana simulada: lunes 01/03/2027 – domingo 07/03/2027.

## 1. Pruebas unitarias conceptuales (PU-01 a PU-08)

No requieren base de datos. Archivo: `Unitarias/PU_ReglasNegocioTests.cs`

| ID | Regla verificada | Método(s) XUnit | Resultado | Causa si es rojo |
|---|---|---|---|---|
| PU-01 | Límite de siete asientos (RT-01, RF-017) | `PU01_CapacidadMaximaSieteAsientos`, `PU01_ReservaConOchoPasajerosSeRechaza`, `PU01_VueloSinAeronaveCapacidadCero` | ✅ Aprobado (5/5) | — |
| PU-02 | Validación de itinerario: ida/regreso y viaje con escala (DP-09) | `PU02_ItinerarioCuatroTramosSeDivideEnIdaYRegreso`, `PU02_DeteccionDeViajeConEscala` | ✅ Aprobado (2/2) | — |
| PU-03 | Continuidad de tramos y conexión mínima (DP-10, RG-25) | `PU03_ConexionValida`, `PU03_AeropuertoDiscontinuoSeRechaza`, `PU03_ConexionCortaSeRechaza`, `PU03_DiasDistintosOCanceladoSeRechaza` | ✅ Aprobado (4/4) | — |
| PU-04 | Estado de reserva / asiento (DP-11, RG-27) | `PU04_EstadoVisualDelAsiento`, `PU04_EstadosQueOcupanYVendibles` | ✅ Aprobado (4/4) | — |
| PU-05 | Día de operación (RF-011) | `PU05_DiaSemanaDeOperacion` | ✅ Aprobado (4/4) | — |
| PU-06 | Ventana de check-in (DP-12) | `PU06_VentanaDeCheckIn` | ✅ Aprobado (1/1) | — |
| PU-07 | Datos del pasajero: cédula ecuatoriana (RF-024) | `PU07_CedulaEcuatoriana`, `PU07_CedulasDePruebaValidas` | ✅ Aprobado (7/7) | — |
| PU-08 | Horario con llegada después de medianoche y candado por vuelo (RF-050) | `PU08_LlegadaDespuesDeMedianoche`, `PU08_CandadoPorVueloSerializaReservas` | ✅ Aprobado (2/2) | — |

## 2. Casos de prueba del enunciado (sección 13.7)

Tipo: **A** = automatizado con XUnit · **M** = manual (con capturas de pantalla).
Los casos A con MongoDB usan una base temporal `AerolineaVIP_Pruebas_<id>` que se crea y se borra en cada prueba.

| ID | Req. | Escenario | Prioridad | Tipo | Archivo / método XUnit | Resultado | Causa si es rojo |
|---|---|---|---|---|---|---|---|
| CP-001 | RF-001 | Registro válido | **Crítica** | A | `CP01_IdentidadTests`: `CP001_RegistroValido`, `CP001_RolesPorCodigoYRegistroSinRolesElevados`, `CP001_PasswordDebilSeRechaza` | ✅ Aprobado (3/3) | — |
| CP-002 | RF-002 | Inicio de sesión válido | **Crítica** | A | `CP01_IdentidadTests.CP002_InicioSesionValido` (SuperAdmin, Administrador, Counter) | ✅ Aprobado (3/3) | — |
| CP-003 | RF-002, RF-005 | Credenciales incorrectas | **Crítica** | A | `CP01_IdentidadTests.CP003_CredencialesIncorrectas` | ✅ Aprobado (1/1) | — |
| CP-004 | RF-005 | Acceso administrativo indebido | **Crítica** | A | `CP01_IdentidadTests.CP004_AccesoAdministrativoIndebido`, `CP004_ControladoresProtegidos` | ✅ Aprobado (9/9) | — |
| CP-005 | RF-009 | Búsqueda por origen, destino y fecha | Alta | A | `CP02_BusquedaYVuelosTests.CP005_*` | ✅ Aprobado (2/2) | — |
| CP-006 | RF-011 | Día de operación no válido | **Crítica** | A | `CP02_BusquedaYVuelosTests.CP006_DiaDeOperacionNoValido` | ✅ Aprobado (1/1) | — |
| CP-007 | RF-010, RF-012 | Verificación de horarios | Alta | A | `CP02_BusquedaYVuelosTests.CP007_VerificacionDeHorarios` | ✅ Aprobado (1/1) | — |
| CP-008 | RF-013, RF-052 | Viaje a Galápagos con escala | **Crítica** | A | `CP02_BusquedaYVuelosTests.CP008_*` | ✅ Aprobado (2/2) | — |
| CP-009 | RF-017 | Límite de siete asientos | **Crítica** | A | `CP03_ReservasTests.CP009_LimiteDeSieteAsientos` | ✅ Aprobado (1/1) | — |
| CP-010 | RF-018, RF-019 | Asignación de aeronave | **Crítica** | A | `CP02_BusquedaYVuelosTests.CP010_*` | ✅ Aprobado (2/2) | — |
| CP-011 | RF-020, RF-047 | Aeronave no disponible | **Crítica** | A | `CP02_BusquedaYVuelosTests.CP011_AeronaveNoDisponible` | ✅ Aprobado (1/1) | — |
| CP-012 | RF-021, RF-022 | Asiento ya ocupado | **Crítica** | A | `CP03_ReservasTests.CP012_*` | ✅ Aprobado (2/2) | — |
| CP-013 | RF-050 | Solicitudes concurrentes | **Crítica** | A | `CP03_ReservasTests.CP013_SolicitudesConcurrentes` | ✅ Aprobado (1/1) | — |
| CP-014 | RF-024 | Datos obligatorios del pasajero | Alta | A | `CP03_ReservasTests.CP014_*` | ✅ Aprobado (2/2) | — |
| CP-015 | RF-025, RF-026 | Creación de reserva | **Crítica** | A | `CP03_ReservasTests.CP015_*` | ✅ Aprobado (2/2) | — |
| CP-016 | RF-027 | Consulta de reservas propias | Alta | A | `CP03_ReservasTests.CP016_ConsultaDeReservasPropias` | ✅ Aprobado (1/1) | — |
| CP-017 | RF-029, RF-030 | Compra con pago aprobado | **Crítica** | A | `CP04_ComprasYPagosTests.CP017_CompraConPagoAprobado` | ✅ Aprobado (1/1) | — |
| CP-018 | RF-030 | Pago rechazado | **Crítica** | A | `CP04_ComprasYPagosTests.CP018_*` | ✅ Aprobado (2/2) | — |
| CP-019 | RF-032 | Cancelación | Alta | A | `CP05_CancelacionCheckInCounterTests.CP019_*` | ✅ Aprobado (3/3) | — |
| CP-020 | RF-035, RF-036 | Check-in válido | Alta | A | `CP05_CancelacionCheckInCounterTests.CP020_CheckInValido` | ✅ Aprobado (1/1) | — |
| CP-021 | RF-035, RF-036 | Check-in no autorizado | **Crítica** | A | `CP05_CancelacionCheckInCounterTests.CP021_*` | ✅ Aprobado (2/2) | — |
| CP-022 | RF-031, RF-033 | Consulta de comprobante | Alta | A | `CP04_ComprasYPagosTests.CP022_*` | ✅ Aprobado (2/2) | — |
| CP-023 | RF-038, RF-039 | Asistencia desde counter | Alta | A | `CP05_CancelacionCheckInCounterTests.CP023_*` | ✅ Aprobado (2/2) | — |
| CP-024 | RF-043, RF-044 | Gestión administrativa | Alta | A | `CP02_BusquedaYVuelosTests.CP024_GestionAdministrativaDeVuelos` | ✅ Aprobado (1/1) | — |
| CP-025 | RF-045, RF-046 | Reporte de ocupación | Media | A | `CP05_CancelacionCheckInCounterTests.CP025_ReporteDeOcupacion` | ✅ Aprobado (1/1) | — |
| CP-026 | RF-048 | Integridad referencial | **Crítica** | A | `CP02_BusquedaYVuelosTests.CP026_IntegridadReferencial` | ✅ Aprobado (1/1) | — |
| CP-027 | RF-051 | Validación en servidor | **Crítica** | A | `CP04_ComprasYPagosTests.CP027_*` (+ `CP014_*`) | ✅ Aprobado (2/2) | — |
| CP-028 | RF-034 | Solicitud repetida | **Crítica** | A | `CP04_ComprasYPagosTests.CP028_*` | ✅ Aprobado (3/3) | — |
| CP-029 | RNF-009 | Diseño adaptable | Alta | M | Ver sección 3 (escritorio / tablet / móvil) | ⏳ Pendiente (manual) |  |
| CP-030 | RNF-017 | Accesibilidad básica | Media | M | Ver sección 3 | ⏳ Pendiente (manual) |  |
| CP-031 | RNF-013 | Restauración de respaldo | **Crítica** | M | Ver sección 3 (mongodump / mongorestore + backup SQL) | ⏳ Pendiente (manual) |  |
| CP-032 | RF-049 | Trazabilidad | Alta | A | `CP05_CancelacionCheckInCounterTests.CP032_Trazabilidad` | ✅ Aprobado (1/1) | — |

## 3. Casos manuales (interfaz, responsividad y respaldo)

| ID | Pasos | Resultado esperado | Evidencia |
|---|---|---|---|
| CP-029 | Abrir Inicio, Buscar vuelos, Asientos, Pago y Panel admin. En el navegador: F12 → «Toggle device toolbar» → probar 1366 px (escritorio), iPad (768 px) y iPhone 12 (390 px). | Sin desplazamiento horizontal; menú colapsa en móvil; mapa de asientos legible. | 3 capturas por pantalla (escritorio/tablet/móvil) |
| CP-030 | Navegar el flujo solo con teclado (Tab/Enter). Revisar que cada campo tenga etiqueta y que los mensajes de error se lean junto al campo. Opcional: Lighthouse → Accessibility. | Foco visible, etiquetas `<label>`, colores del mapa con texto (Disponible/Reservado/Ocupado). | Capturas + puntaje Lighthouse |
| CP-031 | 1) `mongodump --db AerolineaVIP_MongoBD --out respaldo` 2) borrar una reserva de prueba 3) `mongorestore --db AerolineaVIP_MongoBD --drop respaldo/AerolineaVIP_MongoBD` 4) `BACKUP DATABASE AerolineaCore_Identity TO DISK='...'` y `RESTORE` en SQL Server. | La reserva borrada vuelve a aparecer en «Mis reservas»; el login sigue funcionando. | Capturas de consola y de la aplicación |

## 4. Resumen de ejecución

| Fecha | Total | Aprobadas | Rechazadas | Críticas en verde | Observaciones |
|---|---|---|---|---|---|
| 04/12/2026 17:42:52 | 85 ejecuciones XUnit | 85 | 0 | 18 de 18 automatizadas | CP-029, CP-030 y CP-031 (manuales) pendientes de evidencia |

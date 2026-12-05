# Pruebas XUnit — Fase 5 (Segundo Parcial)

```
Pruebas/
├── README.md                     ← esta guía
├── Matriz_Casos_Prueba.md        ← matriz PU-01..PU-08 y CP-001..CP-032 (llenar resultados)
└── AerolineaVIP.Pruebas/         ← proyecto XUnit (net9.0) que referencia a MoldeMVC_Core
    ├── Infraestructura/          ← Escenario (BD Mongo temporal + datos 13.7.1), reloj simulado, auditoría en memoria
    ├── Unitarias/                ← PU-01..PU-08 (sin base de datos)
    └── Funcionales/              ← CP-001..CP-032 automatizables
```

## Qué se necesita

| Requisito | Para qué |
|---|---|
| .NET SDK 9 | compilar y ejecutar |
| MongoDB en `localhost:27017` | pruebas funcionales (crean una base **temporal** `AerolineaVIP_Pruebas_xxxx` y la borran; la base real `AerolineaVIP_MongoBD` no se toca) |
| SQL Server | **no** se necesita: Identity se prueba con una base EF Core en memoria |

Si MongoDB está en otro servidor/puerto: `$env:AEROLINEA_PRUEBAS_MONGO = "mongodb://servidor:puerto"` (PowerShell).

## Opción A — Visual Studio 2022 (recomendada para las capturas)

1. Iniciar MongoDB: `Win + R` → `services.msc` → servicio **MongoDB Server** → Iniciar
   (o en una consola: `"C:\Program Files\MongoDB\Server\9.0\bin\mongod.exe" --dbpath C:\data\db`).
2. Abrir `MoldeMVC_Core.slnx`. En el Explorador de soluciones aparece la carpeta **Pruebas → AerolineaVIP.Pruebas**.
3. Menú **Compilar → Compilar solución** (Ctrl+Shift+B).
4. Menú **Prueba → Explorador de pruebas** (Ctrl+E, T).
5. Botón **Ejecutar todas las pruebas** (Ctrl+R, A).
6. Agrupar por clase (icono «Agrupar por» → Clase) y expandir: cada prueba muestra su nombre `PU-xx` / `CP-xxx` en verde ✅ o rojo ❌.
7. **Evidencia:** captura del Explorador de pruebas completo y una captura por clase expandida.
   Para un caso rojo, haga clic en él: el panel inferior muestra el mensaje y la línea que falló → cópielo a la columna «Causa» de la matriz.
8. Para ejecutar solo los críticos de un módulo: escriba en el buscador del Explorador, por ejemplo `CP-013`.

## Opción B — Consola (dotnet CLI)

Desde la carpeta raíz del repositorio:

```powershell
# 1. Compilar
dotnet build MoldeMVC_Core.slnx

# 2. Ejecutar todas las pruebas con el nombre de cada caso
dotnet test Pruebas/AerolineaVIP.Pruebas --logger "console;verbosity=normal"

# 3. Solo unitarias, solo un caso o solo un grupo
dotnet test Pruebas/AerolineaVIP.Pruebas --filter "FullyQualifiedName~Unitarias"
dotnet test Pruebas/AerolineaVIP.Pruebas --filter "DisplayName~CP-013"
dotnet test Pruebas/AerolineaVIP.Pruebas --filter "FullyQualifiedName~CP04_ComprasYPagosTests"

# 4. Informe para adjuntar (archivo .trx en Pruebas/AerolineaVIP.Pruebas/TestResults/)
dotnet test Pruebas/AerolineaVIP.Pruebas --logger "trx;LogFileName=Resultados_Fase5.trx"
```

Salida esperada al final: `Correctas! - Con error: 0, Superado: 85, Omitido: 0, Total: 85`.

## Cómo está construida cada prueba (patrón AAA)

```csharp
[Fact(DisplayName = "CP-012 Asiento ya ocupado: un segundo cliente no puede tomar el mismo asiento")]
public async Task CP012_AsientoYaOcupado()
{
    await using var esc = await Escenario.CrearAsync();                           // Arrange: BD temporal + datos 13.7.1
    var primero = await esc.ReservarAsync("cliente-1", esc.VueloGuayaquil, (1, 3)); // Act: pasajero 1, asiento 3
    var segundo = await esc.ReservarAsync("cliente-2", esc.VueloGuayaquil, (2, 3));
    Assert.True(primero.Exito);                                                     // Assert
    Assert.False(segundo.Exito);
}
```

- Las pruebas llaman a los **mismos servicios** que usan los controladores (`ReservaService`, `PagoService`, `CheckInService`, …), con las mismas políticas de `appsettings.json` (sección `Politicas`).
- El tiempo se controla con `RelojFijo` (`esc.Reloj.Ahora = ...`): así se prueban la expiración de 30 min, la ventana de check-in y la anticipación de cancelación sin esperar.
- Todo es `async/await` (RT-09).

## Si algo sale en rojo

- `No se pudo conectar a MongoDB en ...` → MongoDB no está iniciado (paso 1). No es un defecto del sistema.
- Cualquier otro rojo → es un hallazgo: documéntelo en `Matriz_Casos_Prueba.md` (resultado ❌ + causa).
  Según las instrucciones de la entrega, **no se corrige** en esta fase.

## Casos manuales

CP-029 (diseño adaptable), CP-030 (accesibilidad) y CP-031 (restauración de respaldo) no se automatizan con XUnit:
siga los pasos de la sección 3 de `Matriz_Casos_Prueba.md` y adjunte las capturas.

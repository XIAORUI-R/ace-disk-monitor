[简体中文](README.md) | [繁體中文](README.zh-TW.md) | [English](README.en.md) | [日本語](README.ja.md) | [한국어](README.ko.md) | [Deutsch](README.de.md) | [Français](README.fr.md) | [Español](README.es.md) | [Português](README.pt.md) | [Русский](README.ru.md)

# ACE Disk Monitor

Una pequeña herramienta para Windows: consulta en tiempo real la E/S de disco de los **procesos relacionados con ACE (AntiCheatExpert)** y te avisa cuando se produce una **escritura anómala**.

Solo utiliza los contadores de E/S de procesos del sistema para mostrarlos: no inyecta código, no instala hooks, no lee ni escribe la memoria de otros procesos, no carga ni modifica controladores y tampoco requiere permisos de administrador.

> ⚠️ **Aviso legal**
> Este proyecto solo lee los contadores de E/S de los procesos locales a través de las API del sistema, **no interactúa con juegos, componentes antitrampas ni ningún software de seguridad**, y no tiene ninguna relación con Tencent / ACE oficial.
> Según las condiciones de servicio de algunos juegos, el uso de cualquier herramienta de terceros puede ser controvertido; evalúalo por tu cuenta y asume el riesgo de su uso.
> Este proyecto se ofrece bajo la licencia MIT «tal cual» (AS IS), sin ninguna garantía expresa o implícita.

---

## Características

- **Detección automática de procesos ACE**: el nombre del proceso coincide con `^(SGuard|ACE-|AntiCheatExpert)`, o la ruta del archivo ejecutable contiene `\AntiCheatExpert\`.
- **Muestreo una vez por segundo**, la interfaz muestra en tiempo real 4 métricas:
  - Velocidad de lectura (MB/s)
  - Velocidad de escritura (MB/s)
  - IOPS de lectura (operaciones/segundo)
  - Operaciones de metadatos (operaciones/segundo, aproximadas con `OtherOperationCount`)
- **Solo alerta por escritura** (tres tipos, con banner rojo + sonido de aviso + registro):
  - **Escritura sostenida**: la escritura total de todos los procesos ACE es ≥ 10 MB/s y se mantiene ≥ 3 segundos
  - **Escritura repentina**: un solo proceso ACE escribe a ≥ 60 MB/s
  - **Escritura acumulada**: la escritura acumulada de una sola sesión es ≥ 50 GB (solo se avisa una vez por sesión)
  - La velocidad de lectura, los IOPS de lectura y las operaciones de metadatos **solo se muestran, no generan alertas**: la vida útil de un SSD depende principalmente de la escritura, la lectura apenas produce desgaste, y la lectura intensa suele deberse a la carga del juego o a la verificación de archivos.
- **Línea base adaptativa**: durante los 60 segundos posteriores al inicio de cada sesión se recopilan muestras tranquilas (lectura y escritura < 3 MB/s); si el número de muestras es ≥ 20, el umbral efectivo se eleva a `max(umbral predeterminado, media + 2.5×desviación estándar)` para evitar falsas alarmas por el ruido de E/S de la propia máquina; si las muestras son insuficientes o la desviación estándar es 0, se vuelve al umbral predeterminado.
- **Muestreo de bajo coste**: se prefiere una única consulta al núcleo con `NtQuerySystemInformation(SystemProcessInformation)` (aprox. 3 ms) para obtener los contadores de E/S de todos los procesos del sistema; al arrancar se realiza una autocomprobación de la estructura comparando con `GetProcessIoCounters` del propio proceso, y si falla se recurre automáticamente a WMI `Win32_Process` (aprox. 50 ms). La línea «Fuente de datos» de la interfaz muestra la ruta que se está usando realmente.
- **Interfaz**: barra de estado superior (punto de estado / texto de estado / fuente de datos / casilla de inicio automático al arrancar / hora), 4 tarjetas de métricas, gráfico de tendencia de lectura/escritura de los últimos 180 segundos, información de la sesión (número de procesos, duración de la sesión, lectura acumulada, escritura acumulada, pico de lectura, pico de escritura, número de alertas), descripción del umbral actual y detalle de los procesos ACE.
- **Residente en la bandeja del sistema**: al pulsar el botón de cerrar de la ventana solo se oculta en la bandeja; doble clic en el icono de la bandeja para restaurarla; menú contextual de la bandeja «Mostrar ventana principal / Salir de la monitorización».
- **Instancia única**: volver a iniciarlo activa la ventana existente, no abre una segunda.
- **Inicio automático al arrancar**: al marcar la casilla se escribe en `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (nombre del valor `ACE硬盘监控`, valor: ruta completa del exe entre comillas), sin necesidad de permisos de administrador.
- **Registros**: `%LOCALAPPDATA%\AceDiskMonitor\log\yyyy-MM-dd.log` (se añade por días, se conserva 30 días; se registran las alertas, el inicio y fin de sesión, las actualizaciones del umbral adaptativo y las excepciones).
- **Gestión global de excepciones**: las excepciones no controladas tanto del hilo de la interfaz como de otros hilos se escriben en el registro, sin mostrar cuadros de error.
- **Redimensionado de la ventana**: la posición de los controles y el tamaño de fuente se escalan proporcionalmente (mínimo 720×520).
- **Cero dependencias**: solo depende de .NET Framework 4.x, incluido en Windows; se compila en un solo archivo y no requiere instalar .NET SDK / Visual Studio / PowerShell.

## Interfaz

<!-- Guarda una captura tras ejecutarlo como docs/screenshot.png y descomenta la línea siguiente -->
<!-- ![screenshot](docs/screenshot.png) -->

| Zona | Contenido |
|---|---|
| Barra de estado superior | Indicador de estado, texto de estado (Esperando procesos ACE… / Monitorizando · procesos ACE n / ⚠ Actividad de disco anómala detectada), fuente de datos, casilla de inicio automático, hora actual |
| Tarjetas de métricas | Velocidad de lectura, velocidad de escritura, IOPS de lectura, operaciones de metadatos |
| Gráfico de tendencia | Últimos 180 puntos de muestreo (aprox. 180 segundos), cian = lectura, amarillo = escritura |
| Información de la sesión | Número de procesos, duración de la sesión, lectura acumulada, escritura acumulada, pico de lectura, pico de escritura, número de alertas |
| Umbral actual | Muestra en tiempo real el umbral de alerta de escritura vigente (se actualiza tras la adaptación) |
| Detalle de procesos ACE | PID de cada proceso ACE, MB/s de lectura/escritura, operaciones de metadatos/segundo |
| Banner de alerta | Cuando se cumple la condición aparece en la parte superior de la ventana con fondo rojo y texto blanco, acompañado del sonido de aviso del sistema (mientras dura, se repite cada 12 segundos) |

## Requisitos

- Windows 10 / 11 x64 (usa .NET Framework 4.x incluido en el sistema)
- No requiere permisos de administrador
- La rama de 32 bits solo conserva los desplazamientos de la estructura y **no está verificada**; se recomienda usar solo x64

## Inicio rápido

### Opción A: ejecutar directamente el programa compilado

1. Haz doble clic en `build-exe.cmd` para generar `ACE-Disk-Monitor.exe` (o descarga el exe de Release);
2. Haz doble clic en `ACE-Disk-Monitor.exe`;
3. Inicia el juego o espera a que aparezcan los procesos ACE; la interfaz pasará automáticamente a «Monitorizando · procesos ACE n»;
4. Cerrar la ventana = minimizar a la bandeja; para salir por completo, haz clic derecho en el icono de la bandeja → «Salir de la monitorización».

### Opción B: compilar manualmente desde la línea de comandos

```bat
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ ^
  /win32icon:ace-monitor.ico /out:ACE-Disk-Monitor.exe ^
  /reference:System.Management.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  ace-monitor.cs
```

(`csc.exe` es el compilador de C# de .NET Framework 4.x incluido en Windows, ubicado en `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\`.)

### Regenerar el icono (opcional)

```bat
python make-icon.py
```

Implementado solo con la biblioteca estándar de Python, genera `ace-monitor.ico` en varios tamaños (16/32/48/64/128/256), sin necesidad de PIL.

## Reglas de alerta y umbrales

Los umbrales predeterminados están escritos en los campos de `MainForm` en `ace-monitor.cs`; tres de ellos pueden sobrescribirse en el registro en `HKCU\Software\AceDiskMonitor` (cadena o número, reiniciar para aplicar): `WriteSustainMBps` (escritura sostenida, MB/s), `WriteSpikeMBps` (escritura repentina, MB/s), `CumulativeGB` (escritura acumulada, GB). El menú contextual de la bandeja ofrece «Silenciar 1 hora / Activar sonido»; el estado de silencio también se guarda en el registro.

| Campo | Valor predeterminado | Descripción |
|---|---:|---|
| `Interval` | 1.0 | Intervalo de muestreo (segundos) |
| `WriteMBps` | 10.0 | Umbral de escritura sostenida (MB/s, total de todos los procesos ACE) |
| `WriteSustain` | 3 | Segundos consecutivos que debe mantenerse la escritura sostenida |
| `SpikeMBps` | 60.0 | Umbral de escritura repentina (un solo proceso, MB/s) |
| `TotalGB` | 50.0 | Umbral de alerta de escritura acumulada por sesión (GB) |
| `Adaptive` | true | Si se activa la línea base adaptativa |
| `BaselineSec` | 60 | Segundos tras el inicio de la sesión para recopilar muestras tranquilas |
| Coeficiente en `UpdateAdaptive` | 2.5σ | Umbral efectivo = `max(umbral predeterminado, media + 2.5×desviación estándar)`, mínimo 20 muestras |

> Nota: tras la adaptación, el umbral de escritura repentina es `max(valor predeterminado de pico, 6 × umbral efectivo de escritura sostenida)` (predeterminado 10 MB/s → 60 MB/s); solo «escritura sostenida / escritura repentina / escritura acumulada» activan realmente una alerta, mientras que lectura/escaneo/metadatos solo se muestran.

## Estructura de directorios

```
ace-monitor.cs        Código fuente del programa principal (C# WinForms, un solo archivo, v2: solo alerta por escritura)
build-exe.cmd         Script de compilación en un clic (llama al csc.exe de .NET Framework 4.x incluido en el sistema, genera ACE-Disk-Monitor.exe)
ace-monitor.ico       Icono del programa
make-icon.py          Genera el icono solo con la biblioteca estándar (Python 3)
legacy/               Versión antigua en PowerShell (v1, incluye alertas de lectura/escaneo, conservada como referencia)
  ace-monitor-ui.ps1      Versión con interfaz gráfica PowerShell + WinForms
  ace-monitor-ui.cmd      Inicia la versión GUI (con ventana de consola)
  ace-disk-monitor.ps1    Versión de consola PowerShell (parámetros más completos: autocomprobación / temporización / registros / monitorización de System)
  ace-disk-monitor.cmd    Script de inicio (en realidad llama a ace-monitor-ui.ps1)
```

## Versión Legacy en PowerShell (legacy/)

v1 es una implementación pura en PowerShell 5.1, no requiere compilación y se puede modificar nada más abrirla:

- El muestreo usa WMI `Win32_Process` (aprox. 50 ms por ronda), sin la ruta rápida de consulta al núcleo.
- **Las alertas incluyen las de lectura**: lectura sostenida (≥15 MB/s × 3), lectura repentina (un solo proceso ≥60 MB/s), IOPS de lectura (≥1000 × 3), escaneo (lectura sostenida + metadatos ≥2000 operaciones/segundo × 3, `-ScanMode`), **lectura** acumulada (`-TotalGB`, predeterminado 4 GB), etc.

### Versión con interfaz gráfica

Haz doble clic en `legacy\ace-monitor-ui.cmd` (o `legacy\ace-disk-monitor.cmd`); la interfaz es similar a la de v2, pero los textos de los umbrales abarcan lectura/escritura/escaneo.

### Versión de consola

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -Quiet -WriteMBps 5 -TotalGB 20
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -SelfTest
```

Parámetros habituales (descripción completa en los comentarios `.PARAMETER` de la cabecera del script):

| Parámetro | Predeterminado | Descripción |
|---|---|---|
| `-Interval` | 1.0 | Intervalo de muestreo (segundos) |
| `-ReadMBps` / `-ReadSustain` | 15 / 3 | Umbral de lectura sostenida (MB/s) y número de muestras consecutivas |
| `-SpikeMBps` | 60 | Umbral de lectura repentina de un solo proceso (MB/s) |
| `-WriteMBps` / `-WriteSustain` | 10 / 3 | Umbral de escritura sostenida (MB/s) y número de muestras consecutivas |
| `-ReadIOPS` / `-IopsSustain` | 1000 / 3 | Umbral de IOPS de lectura |
| `-TotalGB` | 4 | Umbral de alerta de **lectura** acumulada por sesión (GB) |
| `-MetaIOPS` / `-MetaSustain` | 2000 / 3 | Umbral de operaciones de metadatos (para detectar escaneos) |
| `-ScanMode` | true | La detección de escaneo requiere cumplir a la vez la lectura sostenida y el umbral de metadatos |
| `-Adaptive` / `-BaselineSec` / `-AdaptiveFactor` | true / 15 / 3.0 | Línea base adaptativa: muestras tranquilas de los N primeros segundos de la sesión (lectura y escritura < 3 MB/s) para calcular `media + coeficiente×desviación estándar` |
| `-CooldownSec` | 12 | Intervalo de repetición del banner de alerta y el sonido de aviso (segundos) |
| `-DurationSec` | 0 | Sale automáticamente tras N segundos (0 = ejecución continua) |
| `-SystemMBps` / `-SystemSustain` | 0 / 5 | Opcional: monitoriza también la E/S de `System` (PID 4) (se activa si >0) |
| `-LogDir` | `.\ace-monitor-logs` | Directorio de registros (`ace-monitor-events.log`, `ace-monitor-samples.csv`) |
| `-NamePattern` / `-PathPattern` | Ver script | Expresiones regulares para identificar procesos ACE |
| `-NoBeep` / `-NoColor` / `-Quiet` | — | Silencio / sin color / solo eventos y alertas |
| `-SelfTest` / `-SelfTestScan` | — | Modo de autocomprobación: solo observa el propio script y genera carga de lectura/escritura/enumeración para verificar la cadena de alertas; no es para monitorización diaria |

> Nota: en el script legacy, la «alerta acumulada» cuenta la **lectura acumulada**, a diferencia de la «escritura acumulada» de v2.

## Precauciones / Limitaciones conocidas

1. **Solo cuenta la E/S en modo usuario de los procesos ACE**: los procesos cuyo nombre/ruta no coincidan no se contabilizan (si ACE cambia de nombre, se pasará por alto); la E/S de disco emitida por controladores del núcleo o por `System` (PID 4) **no se ve** en la versión C# (la versión de consola legacy puede observar System de paso con `-SystemMBps`, pero solo de forma aproximada).
2. **`OtherOperationCount` es solo una aproximación de las «operaciones de metadatos»**: incluye FSCTL, control de dispositivos, tuberías y demás operaciones que no son lectura/escritura, y solo sirve como referencia relativa; en v2 ya no participa en las alertas.
3. **La consulta rápida al núcleo depende de los desplazamientos de la estructura x64** (`SYSTEM_PROCESS_INFORMATION`: 0x38 / 0x50 / 0xD0, etc.). El programa se autocomprueba al arrancar; si una futura versión de Windows cambia la estructura, recurrirá automáticamente a WMI (la «Fuente de datos» de la interfaz lo mostrará) sin fallar, aunque entonces el coste de muestreo será mayor.
4. **Intervalo de muestreo anómalo** (> 3×Interval, por ejemplo por suspensión o bloqueo del sistema): se descarta esa muestra y se reconstruye la línea base, para evitar que la diferencia de bytes de un intervalo largo se calcule como una velocidad instantánea alta.
5. **Cerrar ≠ salir**: pulsar la × de la ventana solo la oculta en la bandeja; para salir usa el menú contextual de la bandeja; el programa es de instancia única.
6. **Aviso por exe sin firmar**: la primera ejecución puede activar SmartScreen o un falso positivo del antivirus (el programa lee los contadores de E/S de procesos y escribe la clave Run de HKCU). Se recomienda revisar el código fuente y compilarlo uno mismo con `build-exe.cmd`; el `.gitignore` predeterminado del repositorio ignora el exe generado.
7. **Sin interfaz de configuración para los umbrales**: los tres umbrales de escritura pueden sobrescribirse mediante el registro (véase «Reglas de alerta y umbrales»); el resto de parámetros requiere modificar el código fuente y recompilar.
8. **Limpieza automática de registros**: ubicados en `%LOCALAPPDATA%\AceDiskMonitor\log\`, un archivo por día; al arrancar se eliminan los registros de más de 30 días, y una misma excepción se registra como máximo una vez por minuto.
9. **Solo Windows**: no es compatible con macOS / Linux.
10. **`build-exe.cmd` es un script en ASCII puro** (para evitar caracteres corruptos en cmd con distintas páginas de códigos), el archivo de salida se llama `ACE-Disk-Monitor.exe` y se puede renombrar según se necesite; el `ace-monitor-ui.ps1` de legacy es UTF-8 con BOM (necesario para que PowerShell 5.1 reconozca el chino).
11. **Recordatorio de cumplimiento**: al publicarlo en GitHub, ten en cuenta que el proyecto se posiciona como una herramienta de «observación de E/S de disco / diagnóstico de la vida útil de escritura del SSD», evita descripciones como «eludir, crackear, ocultar, contrarrestar el antitrampas»; no subas ningún archivo del juego, controlador ni material de ingeniería inversa.

## Consejos para desarrollo adicional

- Para monitorizar otros programas: modifica las expresiones regulares `NameRe` / `PathRe` en `AceProcessSampler`, o añade palabras clave al array de cadenas `ExtraKeywords` (actualmente no expuesto en la interfaz).
- Para cambiar la lógica de alertas/umbrales/UI: mira la zona de campos de `MainForm` (umbrales), `BuildUI()` (interfaz) y `ProcessSample()` (evaluación y actualización).
- Para cambiar el icono: modifica `make-icon.py`, ejecuta `python make-icon.py` y vuelve a compilar.

## Licencia

[MIT](LICENSE) © 2026 Lingxiaorui

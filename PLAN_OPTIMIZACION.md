# Plan de optimización de SCCosmos

Documento vivo para continuar entre sesiones. Empezado el 31/10/2026.

## Reglas de trabajo

- Bloques pequeños e independientes, autorizados por el usuario; cada uno termina con un informe.
- Cada versión que se saque se publica (desde el 31/10/2026, a petición del usuario): `Herramientas\publicar_version.ps1 -Version X.Y.Z -NotasArchivo notas.md` (sube versión, compila APK y ZIP, commit + push y release en GitHub para actualizar otros dispositivos desde Configuración) y se instala directamente:
  - PC: copiar `SCCosmos\SCCosmos\bin\Release\net10.0-windows\publish\*` a `C:\Users\Usuario\Documents\2 - ESP-BA-01\8 - Otros\SCCosmos\` con la app cerrada (como hace ActualizacionPc con robocopy /E).
  - Móvil: `adb install -r` del APK si está conectado; si no, avisar (o actualizar desde Configuración).
  - Antes de publicar, compilar Android a mano: el script oculta los errores de compilación y podría subir un APK antiguo.
- Sin cambios de esquema, índices ni datos reales sin autorización y sin copia de seguridad previa.
- Respetar `CLAUDE.md`: sin dependencias nuevas, sin actualizar .NET/MAUI/NuGet, sin tocar `bin/`, `obj/` ni archivos generados.
- Ninguna mejora se da por buena sin medirla antes y después con el protocolo de abajo; si no mejora, se revierte.
- Cuota de Claude Pro: lecturas dirigidas, sin subagentes en paralelo, pocas vueltas, sin repetir análisis ya hechos.

## Arquitectura

| Parte | Tecnología | Notas |
|---|---|---|
| `SCCosmos/SCCosmos` | .NET 10, WPF, WPF-UI 4.3 | code-behind; `DatabaseHelper` estático |
| `SCCosmos.Mobile` | .NET MAUI 10.0.90 (Android) | code-behind; `Data/DatabaseHelper.*` (15 parciales); servicios estáticos; sin DI |
| `SincroCompartido` | código fuente compilado en ambas apps | sincronización por registro de cambios (disparadores) por red local y carpeta; convertidores; actualizador |

- Acceso a datos: Microsoft.Data.Sqlite con SQL a mano, síncrono, una conexión por operación.
- BD del PC: `%LOCALAPPDATA%\SCCosmos\sccosmos.db` (31 MB, WAL). 45 tablas, 117 disparadores, 0 índices explícitos.
- Reglas de negocio duplicadas en Windows y Android (causa de discrepancias pasadas).
- WPF-UI envuelve cada página en un `ScrollViewer` (altura infinita): las páginas con tablas que se desplazan solas lo desactivan con `ScrollExteriorPagina`. Su estilo de `DataGrid` deja `CanContentScroll=False` (sin virtualización) si no se fija `ScrollViewer.CanContentScroll="True"`.
- En el PC el motor de sincronización trabaja conectándose a los demás (no queda escuchando en un puerto); si no arranca, se anota `Error.Sincro.Iniciar` en el registro.

## Protocolo de medición

Vigilante de bloqueos (ambas apps, siempre activo): `Bloqueo.UI <pantalla> N ms` cuando la interfaz tarda más de 200 ms en responder.

Windows (Release): `dotnet build SCCosmos\SCCosmos\SCCosmos.csproj -c Release` y ejecutar `bin\Release\net10.0-windows\SCCosmos.exe` con `SCCOSMOS_PERF=1` y `SCCOSMOS_PERF_SALIR=1`: recorre cada página dos veces (`Nav1` con JIT, `Nav2` en caliente) y la visita de referencia (Mérida - Centro, 2026-10) y se cierra. Registro en `%TEMP%\sccosmos_perf.log`; tres pasadas y mediana. Para probar pestañas concretas: UI Automation (`SelectionItemPattern` sobre el `TabItem`).

Android (Release arm64): `dotnet publish SCCosmos.Mobile\SCCosmos.Mobile\SCCosmos.Mobile.csproj -f net10.0-android -c Release -p:RuntimeIdentifier=android-arm64` + `adb install -r` del `*-Signed.apk`. Arranque: `am force-stop` + `am start -W`. Visita de la semana: `am start -n com.companyname.sccosmos.mobile/crc6419d9fc6104e377e1.MainActivity --es sccosmos_destino visita`. Fluidez: `dumpsys gfxinfo` antes y después de pestañas y desplazamientos (pestañas localizadas con `uiautomator dump`). Segundo plano: `input keyevent KEYCODE_HOME` y líneas `Ciclo.*`. Registro: `adb logcat -s SCCosmosPerf` o `adb pull /sdcard/Android/data/com.companyname.sccosmos.mobile/files/sccosmos_perf.log`. El Fold7 tiene dos pantallas: buscar una línea `mCurrentFocus=` con el paquete.

Herramientas: adb en `C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe`; sqlite3 de solo lectura en `C:\Users\Usuario\miniconda3\Library\bin\sqlite3.exe -readonly`. Resultados y APK de cada medición en `%TEMP%\sccosmos_medicion`. En PowerShell, no llamar `R` a una función (es alias de `Invoke-History`) y no usar `|` como marcador de salto de línea en reemplazos de código.

## Hallazgos

✅ medido · 🔎 visto en el código · ❓ hipótesis · ✔️ corregido

| # | Hallazgo | Estado | Bloque |
|---|---|---|---|
| S1 | Android: `.Wait(3 s)` en `OnStop`/`OnSleep` al salir a segundo plano | ✔️ 6,1 s → 0 ms | 1 |
| S2 | Android Visitas: listas dentro de `ScrollView` (sin virtualización) | ✔️ abrir 653 → 264 ms | 2 |
| S2b | Android Visitas: tarjeta de persona pesada (unas 80 vistas), con un `Button` transparente en cada uno de sus 6 meses | ✔️ v2.1.19: toque directo en la casilla, sin botón ni envoltorios (18 vistas menos por tarjeta; 490 → 364 nodos en pantalla). Con 6 rondas por versión alternando en el móvil: primera pasada p99 75 → 57 ms; segunda, tirones 7,6 → 2,6 % y p99 59 → 43 ms. 0 píxeles distintos; cada casilla abre su mes, también en tarjetas recicladas | 2 |
| S3 | Windows Visitas: al abrir se cargaban todas las pestañas; Territorios costaba 300–380 ms. (La tabla no era el problema: solo muestra el grupo elegido, ~18 filas.) | ✔️ bloqueo 484 ms → ninguno en 4 de 6 aperturas | 2 |
| S4 | Windows: Visitas, Asambleas y Correspondencia se recreaban al llegar cambios de otro equipo | ✔️ ahora aviso «Hay cambios de otro dispositivo · Actualizar» (sin probar con cambios reales) | 2 |
| S5 | Sincro: cada 1 s por par (y cada 6 s en la carpeta) se recorría `SCCosmos_Cambios` aunque no hubiera cambios | ✔️ marca barata (fecha de escritura de la BD y su WAL) + consulta forzada cada 30 s; sin cambio de esquema. CPU en reposo del PC sin mejora medible (1,1 % → 1,3 %, pendiente de analizar); en el móvil, por medir | 3 |
| S6 | Guardados borrar + reinsertar (D 8.642 / I 5.716 / U 693 en el registro); borrados nunca podados | ✔️ v2.1.7: `ActividadPersonas` (57 % de los cambios), guardar una ficha sin cambios 48 → 0. v2.1.8: instantánea mensual de `Personas`, 2 → 1. v2.1.9: importación de territorios en Windows, reimportar igual 1.940 → 0. v2.1.10: programa de la visita en Windows, reimportar igual 56 → 0. v2.1.11: asambleas (partes y organigrama, 94 → 0 al guardar sin cambios) y reunión de precursores (sesiones y partes, 28 → 0). v2.1.24: RSC en Windows y Android con `RscGuardado` (SincroCompartido): cada registro conserva su `Id` y solo se escribe lo que cambia. Con la regla anterior, guardar lo mismo generaba 20 cambios y dos dispositivos guardando a la vez dejaban 8 asistentes y 4 grupos en vez de 4 y 2; ahora 0 cambios y sin duplicados (pruebas 20 a 22, y las llamadas reales de cada app sobre copias de la base con datos inventados; sin probar desde la pantalla, porque escribiría en la base real). v2.1.22: importación de territorios en Android, con la regla de S20. v2.1.26: importación del programa en Android, reimportar igual — 0 cambios. Poda de borrados analizada el 02/11 y sin cambios: 8.709 borrados, casi todos de este mes; podarlos arriesga resucitar filas en un dispositivo que vuelva tras mucho tiempo y apenas ahorra | 3 |
| S7 | `InicializarDatabase()` completo (~100 ms) en cada `ObtenerCongregaciones` | ✔️ Personas 450 → 220 ms | 1 |
| S8 | `PersonasPage` no se daba de baja de `ProgresoCambiado` | ✔️ | 1 |
| S9 | Circuito, Asambleas y Correspondencia: primera apertura 200—400 ms | ✔️ Analizado (01/11): los datos tardan menos de 10 ms; el tiempo es construir y dibujar la página (Circuito 450 ms solo la primera vez, por ser la primera tabla de la sesión). Sin cambios: mantener páginas en memoria alteraría el refresco y el aviso de cambios (S4), y aligerar el XAML tiene riesgo visual | 2 |
| S10 | Windows sin ReadyToRun: el código de la app se compilaba al usarse por primera vez | ✔️ v2.1.15: publicación win-x64 precompilada (solo en el script de publicación, no en el proyecto). Arranque hasta la ventana 177 → 156 ms, bloqueo del arranque ~550 → ~500 ms, bloqueos totales —18 %, primera apertura de páginas —3 %; ZIP 87,1 → 60,5 MB. Selenium (Firefox) encuentra `selenium-manager.exe` en la raíz: comprobado | 5 |
| S11 | `Thread.Sleep` fijos en Selenium (6—51 s; en segundo plano) | Analizado (02/11), sin cambios: 144 esperas fijas en los flujos contra webs externas (JW Hub, stream, envíos). Cambiarlas exige probar contra esas webs con la sesión del usuario y no bloquean la interfaz. Pendiente de poder probarlo con esa sesión | 5 |
| S12 | Fotos sin `DecodePixelWidth` / `Freeze` / caché | ✔️ Analizado (02/11), sin cambios: 479 fotos actuales, mediana 128×171. Decodificar las 46 de la congregación mayor cuesta 16,8 ms en total y con `DecodePixelWidth` 19,7—22,4 ms: más lento. Solo 2 fotos son grandes (la mayor, 6 ms y 3,9 MB) | 5 |
| S13 | Windows Calendario sin virtualizar: se creaban las 210 semanas | ✔️ 1.404 → 231 ms | 2 |
| S13b | Calendario: creaba 88 filas (caché de una página por arriba y por abajo) con ~9 `ui:Button` por fila, sin reciclar | ✔️ v2.1.16: `VirtualizationMode=Recycling` y caché de 6 filas por lado. Bloqueo al dibujar 204—247 ms → ninguno por encima de 200 ms; segunda navegación 488—516 → 316—322 ms. Comprobado con capturas: misma vista y misma posición de la semana actual, sin filas en blanco al desplazarse | 2 |
| S14 | Sincro por carpeta: vaciado al salir o cerrar y atasco del canal | ✔️ resuelto. v2.1.3: al vaciar ya no se leen los archivos de los demás. v2.1.4, causa real: al compactar, la posición publicada retrocedía hasta el dispositivo más atrasado (uno abandonado la dejaba en 0) y la carpeta republicaba lo mismo sin llegar nunca a lo reciente; ahora conserva los últimos 2.000 cambios y no retrocede. PC 16.192 → 55.097 de 55.097 en 40 s; envío del móvil al salir 3,7 s → 5 ms; en reposo la carpeta queda quieta | 3 |
| S15 | Windows arranque: los 117 disparadores se rehacían con ~240 commits | ✔️ parcial: 131 → 57 ms; bloqueo al arrancar 625 → 548 ms (el resto es WPF/JIT: S10) | 2 |
| S16 | Sincro por carpeta: el lector solo notaba que otro dispositivo había compactado su archivo si tenía menos líneas de las ya leídas; si volvía a crecer antes de leerlo, se saltaban líneas (cambios) | ✔️ v2.1.5: guarda también la huella (SHA-256 abreviado) de la última línea leída (`ArchivoHuella::`, estado local) y, si no coincide, relee desde el principio. Probado alterando la huella: releyó una vez (12 confirmaciones), contador sin cambios, huella restaurada y sin bucle | 3 |
| S17 | Sincro por carpeta: en cada pasada (cada 6 s con la app abierta) se leía entero el archivo de cada dispositivo aunque no hubiera cambiado | ✔️ v2.1.6: el listado trae tamaño y fecha de cada archivo (Windows: `DirectoryInfo`; Android: la misma consulta SAF) y solo se lee si cambia; relectura de seguridad cada 2 min. PC: cada pasada leía 1.277 KB, asignaba 6,4 MB y provocaba una recolección completa; CPU en reposo 1,15 % → 0,65 %. Emulador: 2.904 KB y 151-278 ms por pasada → 0 lecturas sin cambios | 3 |
| S18 | Android: no hay selector de la carpeta compartida en Configuración (quitado el 19/10, commit `6125493`) | intencionado: el usuario no quiere elegir la carpeta a mano; no se cambia | — |
| S19 | Android, instalación nueva sin base importada: Configuración mostraba «no such table: Configuracion» y las filas de las tablas que no sabía crear se descartaban | ✔️ v2.1.28 (fase 2): `EsquemaBase` con las 39 tablas del PC. Solo actúa si la base aún no tiene `Personas` | 4 |
| S20 | Windows: cada importación de territorios dejaba en blanco `NombreVinculado` en toda la congregación y el enlace automático los recalculaba al ver la tabla, así que se perdían los puestos a mano (110 hoy). Android los conservaba por nombre de territorio, lo que habría mezclado los de 212 territorios con varios vínculos. Además, la tabla solo guardaba la primera fila de cada nombre (615 filas se muestran sin vínculo guardado y no cuentan como devueltos) y podía sustituir un vínculo puesto a mano al mirar otro año | ✔️ v2.1.22: `TerritoriosImportados` (SincroCompartido), la misma regla en Windows y Android: conserva el vínculo de la misma asignación y, si es nueva, el de esa persona cuando es único. `CrearCeldaVuelta` solo guarda si la fila no tiene vínculo. Pruebas 18 y 19. Sin probar en real: esa rama de la tabla con filas pendientes y la importación desde el móvil | 3 |
| S21 | Fusión de duplicados (Windows, `FusionarYBorrarDefinitivo`): la actividad de la persona de origen se traspasaba con un único UPDATE; si las dos tenían actividad del mismo mes, la restricción UNIQUE lo hacía fallar entero (error oculto) y, al borrar la persona de origen, toda su actividad se perdía en cascada | ✔️ v2.1.14: se traspasan solo los meses que no tiene la persona que se conserva (comparando sin mayúsculas ni espacios); en los repetidos queda el suyo. Prueba con el bloque real en 5 casos: con 2 repetidos + 2 propios, antes se perdían los 2 propios y ahora pasan | 4 |
| S22 | Parches de datos (2 UPDATE + 1 DELETE) en cada `InicializarDatabase`, que también se llama al pedir las congregaciones (20 sitios en Windows): toman el bloqueo de escritura aunque no corrijan nada y esperan si la sincronización está escribiendo | ✔️ v2.1.17: lectura previa (`HayParchesPendientes`) y solo se escribe si hace falta. 6,3 → 3,2 ms por llamada; con otra conexión escribiendo, 3,3 s y 3 errores → 4 ms y ninguno (prueba con espera de 1 s por sentencia; la app espera hasta 30 s) | 3 |
| S23 | Red: un dispositivo nuevo (o reinstalado) recibía el registro entero (23.167 cambios) a un lote de 200 por segundo, y lo escrito entretanto iba detrás | ✔️ v2.1.18: el siguiente lote sale cuando el otro confirma haber aplicado el anterior (se comprueba cada 100 ms; si la confirmación no llega, un lote por segundo como antes). 117 → 16—17 s en el PC, con los datos ya presentes en el receptor; protocolo sin cambios. En Android las alertas se recalculan agrupadas (2 s) y no con cada lote. Sin medir en el móvil | 3 |
| S24 | Android Inicio: bloqueos de 225—417 ms al abrir (7 en dos días de uso real según el registro del móvil; `Inicio` mediana 308 ms, máximo 881 ms). Es la pantalla que más se abre. Hipótesis: S25 los agravaba (114 MB en memoria en cada arranque) | ✔️ Uso real del 02/11 tras S25 (incluye mis arranques de prueba): 71 aperturas de `Inicio`, mediana 175 ms (antes 308) y máxima 329 ms (antes 881); 4 bloqueos en `Inicio` y 3 en otras pantallas. Mejora medida; solo se reabre si reaparece | 2 |
| S25 | Android: el código antiguo de sincronización sigue activo en cada arranque en frío. `App.xaml.cs` llama a `ImportarSiHayCambiosAsync` antes de `SincronizacionMobile.Iniciar`, que es quien activa `NuevaSincroActiva`, así que sus protecciones no actúan. Lee las 4 copias de conflicto (114 MB), llama a la fusión sobre la base real y crea copias de seguridad de 32 MB; 2,3 s en cada arranque (mediana de 51). La fusión solo falla porque falta `SCCosmos_RegistroCambios` en ese instante. Si la app muere entre `AutoSyncService.Iniciar` (la crea) y `SincroAlmacen.Asegurar` (la borra), la siguiente vez se ejecuta: unas 390 filas resucitadas y 190 revertidas por copia, propagadas a los demás. `sccosmos_fusion.db` del 01/11 23:51 indica que ya estuvo cerca. Sin daño: 37 de 39 tablas idénticas al PC | ✔️ v2.1.20 (fase 0): puerta cerrada desde el inicio del proceso y sin crear el registro antiguo. `Arranque.SyncDiferido` 2.329 → 210—247 ms; sin copias `antes_de_fusion` nuevas. Fase 0b: `sccosmos.db` y las 4 copias de conflicto fuera de la carpeta | 4 |
| S26 | Motor: los binarios se envían en base64 (`SincroMensajes`) y nada los devolvía a binario al recibir, así que quedaban como texto. Afectaba a `Documentos.ContenidoArchivo`, la única columna `BLOB`; en el móvil, al S-303 Id 90. Ambas apps leen con `(byte[])reader.GetValue`, que con texto lanzaría `InvalidCastException` | ✔️ v2.1.21: `EscribirFila` restaura el binario según el tipo de la columna y `Asegurar` repara lo existente sin anotarlo como cambio. Protocolo sin cambios. Pruebas 16 y 17 (fallaban antes del arreglo). En el móvil real: 0 celdas distintas de 551 | 4 |
| S27 | `Congregaciones` Id 17: el PC tenía correo de AV (`IdZoom` y `ClaveZoom` vacíos) y el móvil NULL en las tres. Causa probable: el móvil editó la fila el 25/10 antes de tener esas columnas y no había vuelto a cambiar | ✔️ 02/11: fila reenviada desde el PC con un `UPDATE` que no cambia datos; comprobado en el móvil real | 4 |
| S28 | Windows y Android: `GuardarConfiguracion` usaba `INSERT OR REPLACE`, así que guardar una clave con el mismo valor se anotaba como cambio y viajaba a los demás dispositivos. Abrir Correspondencia en Windows reescribe 14 claves `Asunto_*` cada vez | ✔️ v2.1.23: si el valor no cambia no se escribe. Recorrido completo de la app sobre la base real: 28 cambios → 0. En una copia: clave nueva y valor distinto se siguen anotando | 3 |
| S29 | Motor: SQLite da a cada alta el mayor `Id` que conoce más uno, así que dos dispositivos que dan de alta sin verse eligen el mismo y, al sincronizarse, la fila más reciente sustituye a la otra, que se pierde sin aviso (y, en `Personas`, sus datos asociados pasarían a la otra). Reproducido en el banco con donaciones (pruebas 23 a 25). En los datos reales no hay indicios de pérdida: las 20 donaciones añadidas siguen ahí y las 5 tareas sin fila coinciden con 5 borrados | ✔️ v2.1.25: los móviles dejan un hueco de 100.000—199.900 `Id`, propio de cada dispositivo, antes de su siguiente alta; lo amplían al arrancar, al recibir y antes de enviar (`SaltarIds`, sobre `sqlite_sequence`, que no se sincroniza). El PC numera como siempre. Sin cambios en el protocolo ni en los puntos de alta. Límites: una ráfaga de 100.000 altas en una tabla sin sincronizar, y un móvil con una versión anterior sigue numerando como antes. En el móvil real: las 25 tablas con su hueco de 143.300, alta de prueba con `Id` 143.331 (deshecha) y registro sin cambios; las 337 columnas de las 39 tablas, iguales que en el PC | 3 |
| S30 | Android: cierre forzado real en el móvil (02/11, 20:18). La sincronización de JW Hub corre en un servicio `dataSync`, que Android corta a las 6 horas; el servicio no atendía el aviso (`OnTimeout`) y Android cerraba la app. No es un bloqueo: recorre a las personas una a una y tarda horas (03:00 → 08:40 y 14:15 → 20:18, según el sistema), así que una pasada algo más lenta lo provoca y se pierde lo extraído. Además, `JwHubAccionesAndroid.EvaluarJsAsync` esperaba sin límite | ✔️ v2.1.27: tipo `specialUse`, sin ese tope (si la app se publicara en Google Play habría que justificarlo); `OnTimeout` detiene el servicio limpio; tope propio de 10 horas con aviso; 30 s por llamada al navegador y 15 min para los nombramientos. Se anota el tiempo cada 50 personas (`JwHub.Personas`). Emulador con el límite a 30 s: con el tipo antiguo y sin atender el aviso, cierre forzado; con `OnTimeout`, parada limpia; con `specialUse`, no lo corta. En el móvil real: arranca con el tipo nuevo y se cancela bien. Sin comprobar: una pasada completa real (la primera, el 03/11 a las 03:00; mirar `JwHub.Personas` en el registro del móvil) | 4 |
| S31 | Sincro por carpeta: cuando cambiaba el archivo de otro dispositivo se leía entero (en el móvil, 1,2—1,7 MB cada 30 s mientras el PC estaba en uso). Además, cada publicación leía dos veces el archivo propio entero solo para saber si existía y cuánto ocupaba, y en Android lo volvía a leer y lo reescribía para añadir una línea (hasta 2 MB) | ✔️ v2.1.29: lee desde el inicio de la última línea leída y comprueba su huella (S16); si no coincide, lee entero como antes. Las líneas a medias se ignoran hasta que estén completas. El tamaño se consulta sin leer y Android añade al final (`wa`, con la reescritura como alternativa). Prueba 29: archivo de 75 KB, 10 KB leídos para una línea nueva; sin la huella, falla. En el móvil real, sobre la carpeta de verdad: añadir, leer desde una posición y tamaño correctos; entero 26—53 ms frente a 7 ms | 3 |
| S32 | Precursores y misioneros: no se veía mes a mes el adelanto o atraso en la ficha, no había forma de indicar un requisito reducido ni salud delicada, y las horas en otras actividades (crédito) solo estaban en las notas. Además, en Android el requisito de un regular que empezó a mitad de año salía del prorrateo guardado por Windows dividido otra vez entre 12 | ✔️ v2.1.30: `RequisitoFijado` y `SaludDelicada` en `Personas` (en el registro raíz), `Credito` en `ActividadPersonas`, regla común en `RequisitoPrecursor`. Tope: `max(horas, min(horas + crédito, 55))`. El crédito sale de las notas si la casilla está vacía (311 de 340 notas con cifras; misma cifra en PC y móvil sobre las notas reales). Pruebas 30 y 31 | 3 |
| S33 | Guardar la ficha de una persona reescribe `Cursos` de `«»` a `«0»` en sus meses sin tocar: no se ve, pero genera un cambio por fila (hasta 2.246 si se guardaran todas) | ✔️ v2.1.33: se compara por el valor mostrado. Encontrado en el incidente del 03/11 | 2 |
| S34 | Conversor del S-21: una casilla marcada con un aspa de esquina a esquina se daba por vacía, y faltaban precursores, nombramientos y meses | ✔️ v2.1.31: `DetectarCasillas` exige dos diagonales cruzadas. Sobre 3.767 PDF: 0 excepciones, las mismas tarjetas, ninguna casilla de cabecera perdida, 63 precursores más. Frente a la base, «Participó» pasa de 0 a 569 de 583 | 2 |
| S35 | La tabla Ministerio mostraba la instantánea del S-21 aunque la ficha hubiera cambiado después; en Android se arrastraba a los meses siguientes. En las últimas visitas, 67 personas salían con el servicio o el nombramiento desfasados | ✔️ v2.1.31: regla común `InstantaneasVisita`: la última visita y lo posterior muestran la ficha; las anteriores, la instantánea más reciente hasta ese mes. Una visita se congela al importar la siguiente, con lo que mostraba. Comparado con la regla antigua en las 27 combinaciones de congregación y mes: nadie entra ni sale. Prueba 32 | 3 |
| S36 | Fichas duplicadas: al retirar la fusión heredada volvieron a insertarse fichas de JW Hub ya fusionadas (13 parejas en una congregación, con el mismo nombre de Hub y foto); además, importar con el nombre en otro orden o sin acentos creaba una ficha nueva. La fusión no pasaba las asignaciones a la ficha que queda | ✔️ v2.1.31, para que no se repita: `NombresPersona` (mismas palabras, fechas compatibles, una sola ficha) y `ReferenciasPersona`. Pruebas 33 y 34. Fusionadas el 03/11/2026, con autorización y copia de seguridad, esas 13 parejas y otra más de otra congregación (la misma persona con y sin acento): de 1.079 a 1.065 fichas, sin perder más que 12 meses repetidos. Falta reimportar el S-21 de esa congregación para recuperar la actividad perdida | 3 |
| S37 | La página Personas de Windows mostraba las bajas y las contaba en sus filtros (Inicio y Android ya las excluían; la baja sí se detectaba) | ✔️ v2.1.31: ocultas salvo la casilla «Bajas: Mostrar», y fuera del mapa | 2 |
| S38 | Importar en Windows: «Finalizar» reescribía la ficha con la tarjeta, incluso con campos vacíos y por encima de lo elegido al resolver un conflicto. Con S35 se vería en la tabla | ✔️ v2.1.31: la tarjeta solo rellena; las fichas decididas o con conflicto sin revisar conservan sus datos (la actividad sí se guarda). La ventana indica la ficha de cada tarjeta. La fecha aproximada de JW Hub (01/01/año) no es conflicto: la exacta la sustituye si el año encaja. Quien entra como persona nueva también tiene instantánea. Reimportar lo mismo ya no reescribe la actividad | 3 |
| S39 | 17 asignaciones de programas apuntan a personas que ya no existen, restos probables de fusiones antiguas (12 de asambleas, 5 de la visita) | ✔️ v2.1.50 (autorizado): 5 apuntan ya a la ficha actual de esa persona (por su nombre de JW Hub) y 12 quedan sin asignar. Los −1/−2 son marcas de la app, no referencias rotas | 1 |
| S40 | Fusionar dos fichas borra las instantáneas de la que desaparece: si la que queda no tiene la de ese mes, esa visita pasa a mostrar la ficha actual | ✔️ v2.1.33: pasan a la ficha que queda (`ReferenciasPersona`), en las dos apps | 1 |
| S41 | Android marca como cambio un nombramiento o servicio vacío en la tarjeta; Windows ya no: la tarjeta solo rellena | ✔️ v2.1.49: Android solo cuenta el nombramiento o el servicio si la tarjeta los trae | 1 |
| S42 | Conversor: 2.119 de 7.583 PDF son formularios con los campos solo en la página (sin registrar en el documento). Se leían por su aspecto y la cabecera salía casi siempre como hombre, anciano y precursor regular (1.197 mujeres, 1.696 y 1.492 casillas vacías); también se perdían fechas y actividad. No llegó a los datos reales: los repartos de cada congregación son normales | ✔️ v2.1.32: se leen de sus campos. Las 2.119 cabeceras coinciden con la casilla real, sin tarjetas perdidas ni nuevas | 3 |
| S43 | Conversor: el año de servicio de los formularios sumaba siempre 1, pero cada secretario escribe el año en que acaba, el año en que empieza o «25.26» (que se guardaba tal cual). Reimportar podía llevar las horas a meses que aún no han pasado | ✔️ v2.1.32: rango, si no el nombre del archivo, si no la fecha del archivo descarta lo imposible; sin más pistas, el año en que empieza. Frente a las horas de la base, en las carpetas recientes: de 0 a 288 meses, de 95 a 178 y de 0 a 170 en su año. Queda sin resolver una carpeta con dos años de un mismo secretario si ninguna pista lo decide | 3 |
| S44 | Una tarjeta puede estar mal (hay S-21 con precursor regular marcado en quien no lo es): rellenaba sola el nombramiento o el servicio de una ficha con cuenta de JW Hub, que es quien manda en esos datos | ✔️ v2.1.32: se pregunta como conflicto y se propone dejar la ficha como está. En el formulario, lo que la tarjeta no trae ya no se ofrece para vaciar el campo | 2 |

Otros riesgos: 504 `catch {}` vacíos y 383 `async void` (desde la v2.1.3 hay manejador global: `RegistroErrores` en ambas apps); sincronización heredada (AutoSync y fusión) aún en Android; seguridad: APK firmado con la clave de depuración, `allowBackup=true`, clave de sincronización de 8 dígitos.

## Plan por bloques

| Bloque | Contenido | Estado |
|---|---|---|
| 0 | Medición: vigilante de bloqueos, recorrido de medición y línea base | hecho (31/10) |
| 1 | Lag rápido: S1, S7, S8 | hecho (31/10) |
| 2 | Pantallas pesadas: S13, S2, S3, S15 (v2.1.2), S4 (v2.1.3), S13b (v2.1.16) y S2b (v2.1.19) hechos; S9 analizado sin cambios; S24 mejora medida en uso real | en curso |
| 3 | Sincronización y BD: S23 (v2.1.18), S22 (v2.1.17), S5 (v2.1.3), S14 con el atasco de la carpeta (v2.1.3—2.1.4), S16 (v2.1.5) y S17 (v2.1.6) hechos; S6 en curso (actividad, personas, territorios, programa de la visita y asambleas en v2.1.7—2.1.11; RSC en v2.1.24); `Id` duplicados entre dispositivos resueltos (S29, v2.1.25); poda de borrados analizada y sin cambios (S6); pendientes índices solo si se justifican (con copia) | en curso |
| 4 | Estabilidad: manejador global de errores (v2.1.3); errores del motor de sincronización (v2.1.12) y de guardados de Windows y sincronización de Android (v2.1.13) anotados; pérdida de actividad al fusionar duplicados corregida (S21, v2.1.14); pendientes reglas comunes en SincroCompartido con pruebas y retirar la sincro heredada | en curso |
| 5 | Compilación: ReadyToRun en Windows hecho (S10, v2.1.15) | hecho |
| 6 | Visual: tema común sobre los colores Fluent de WPF-UI (`Recursos/Tema.xaml`, 07/11); Inicio (v2.1.35) y Personas (v2.1.36) renovadas y aprobadas por el usuario; Visitas, marco y Ministerio (v2.1.37, «Continúa» tras ver la comparación), Programa y Notas (v2.1.38), Información y Grupos (v2.1.39), Territorios, Contabilidad y S-303 (v2.1.40: Visitas completa), Ruta, Asambleas y Escuelas (v2.1.41; sus colores, en la v2.1.42), Correspondencia, Configuración, Rendimientos, RSC, Archivo del circuito, Descargas, Tareas, Circuito, Actividad y Personas › Nombramientos (v2.1.42, con `Herramientas\tema_xaml.ps1`), ventanas y diálogos (v2.1.43: Windows completa), Android: paleta de `Diseno.xaml` en las vistas y barra de estado (v2.1.44), mejoras pedidas por el usuario (v2.1.45; el usuario prefiere no contestar una pregunta por pantalla: se le enseña la comparación y se sigue); se sigue pantalla a pantalla enseñando antes y después (capturas con `Herramientas\Capturas`, sobre una copia de la base y sin motor). Medido antes: 222 colores distintos en 1.045 usos, 14 tamaños de letra y 10 radios en los XAML de Windows | en curso |
| 7 | Pruebas: banco `SincroPruebas` en el repositorio (02/11): 31 pruebas de extremo a extremo del motor sobre copias de la BD (red A/B/C y un dispositivo nuevo; carpeta D/E con el `CanalArchivosPc` real). Comprobado que detecta los fallos que protege: sin la huella de S16 falla la 12 y con el atasco original falla la 14. Unos 2,5 min, 20 rondas seguidas estables. `publicar_version.ps1` lo ejecuta antes de publicar si cambió el código de la sincronización y no publica si falla (`Herramientas\probar_sincro.ps1`; escape `-SinPruebas`). Reglas de Windows: proyecto `PruebasWindows` (04/11), código real de `DatabaseHelper` y de las ventanas sobre una base temporal con datos inventados; `publicar_version.ps1` lo ejecuta siempre (`Herramientas\probar_reglas.ps1`, desde el 07/11); pendiente ampliarlo | en curso |

## Retirada de la sincronización heredada (plan, 02/11/2026)

Solo afecta a Android: `AutoSyncService` (905 líneas), `FusionBaseDatosService` (1.440), `DatabaseSyncService` (312) y los métodos de la base de `SyncFolderService`. En Windows solo queda la copia inicial de un uso en `DatabaseHelper.RutaBaseDatos`.

Datos medidos: el registro nuevo está completo (39 tablas, 14.321 filas, 0 sin entrada). Android no sabe crear 20 de sus 39 tablas y desde el 19/10 no hay selector de carpeta, así que hoy un dispositivo nuevo no se puede preparar (S19). `EliminarArchivo` nunca borra (`ContentResolver.Delete` sobre una URI de documento), por eso las copias de conflicto siguen ahí.

| Fase | Qué | Riesgo | Autorización |
|---|---|---|---|
| 0 | Cerrar la puerta: `NuevaSincroActiva` activa desde el arranque y no crear el registro antiguo | Bajo | ✔️ Hecha (v2.1.20) |
| 0b | Sacar `sccosmos.db` y las 4 copias de conflicto de la carpeta compartida. Copia verificada por SHA-256 en `%LOCALAPPDATA%\SCCosmos\copia_base_carpeta_20261102`. Syncthing lo propagó al móvil en 71 s (allí quedan en `.stversions` hasta que se limpien) | Bajo; reversible | ✔️ Hecha (02/11) |
| 1 | Quitar el código muerto (unas 2.600 líneas). Antes, mover los avisos de tareas (`VerificarAsync`, cada 30 s) a su propio temporizador: hoy viven en el bucle de `AutoSyncService`. Conservar `MigrarDesdeCarpetaAsync` e `ImportarAsync`. Borrar en el móvil `sccosmos_fusion.db` y las copias `antes_de_fusion` (unos 128 MB) | Medio: toca el arranque | ✔️ Hecha (v2.1.49): fuera 2.683 líneas, los avisos de tareas con su propio temporizador y, en el móvil, una limpieza única de 125,6 MB |
| 2 | Dispositivo nuevo sin copia de la base: el esquema de las 39 tablas va en la app (`EsquemaBase`, antes de la primera sincronización: las filas de una tabla que no existe se descartan y no se vuelven a enviar) y todo se recibe por red. Pruebas 27 (dispositivo vacío, 18 s y 39 tablas iguales) y 28 (esquema igual al real; una base en uso no se toca; una a medias se completa). En el emulador, instalación limpia contra una copia de la base: 39 tablas al arrancar, 25.438 cambios en unos 40 s y 337 columnas iguales, sin errores. La clave y la dirección se pusieron por código en esa prueba; sin probar con un móvil nuevo real ni escribiéndolas en pantalla | Medio | ✔️ Hecha (v2.1.28) |

## Mediciones


### Línea base — 31/10/2026 (Release; Windows: mediana de 3 pasadas; Android: Galaxy Z Fold7, pantalla exterior)

| Medida | Resultado |
|---|---|
| Windows: arranque (ventana) / bloqueo al arrancar | 263 ms / 625 ms |
| Windows: bloqueo al abrir Calendario / Visitas / Personas | 1.404 / 483 / 387 ms |
| Windows: 1ª → 2ª apertura | Circuito 401 → 145; Correspondencia 200 → 140; Archivo 242 → 163; Asambleas 240 → 198 |
| Android: arranque en frío | 415 ms; sin bloqueos |
| Android: abrir la visita / volver a Ministerio | bloqueo 653 / 315 ms |
| Android: desplazar la lista | 5,98 % con tirones; p90 7 ms; p99 48 ms |
| Android: salir a segundo plano | bloqueo 6,1 s (envío sin terminar) |

### Después (v2.1.2) — 31/10/2026

| Medida | Antes | Después |
|---|---|---|
| Android: salir a segundo plano | 6,1 s | 0 ms; el envío termina en segundo plano en 4,0–4,4 s |
| Android: abrir la visita / cambio de pestaña | 653 / 315 ms | 264 / 240 ms |
| Android: desplazamiento con tarjetas ya creadas | p90 7 ms | p90 5 ms; p99 44 ms |
| Windows: Calendario | 1.404 ms | 231 ms (88 filas creadas de 210) |
| Windows: Personas | 387 ms de bloqueo; apertura ~450 ms | sin bloqueo; ~220–250 ms |
| Windows: Visitas | 484 ms en 6 de 6 aperturas | ninguno > 200 ms en 4 de 6 (208 y 305 ms en las otras) |
| Windows: Territorios (al abrir su pestaña) | — | 305 ms |
| Windows: preparación de la sincro al arrancar / bloqueo al arrancar | 131 / 625 ms | 57 / 548 ms |

## Registro de cambios

- 31/10/2026 · Bloque 0: vigilante de bloqueos y registro en archivo (`Perf.cs` en ambas apps), recorrido de medición en `MainWindow` (`SCCOSMOS_PERF`), medidas `Ciclo.*` en Android.
- 31/10/2026 · S1: el vaciado al salir se lanza en segundo plano (`SincronizacionMobile`, `App.OnSleep`, `MainActivity.OnStop`).
- 31/10/2026 · S7: `InicializarDatabase` asegura el esquema una vez por ejecución; los parches de datos siguen en cada llamada.
- 31/10/2026 · S8: `PersonasPage` se suscribe a `ProgresoCambiado` al cargarse y se da de baja al descargarse.
- 31/10/2026 · S13: `TablaRuta` con `CanContentScroll="True"` y `ScrollUnit="Pixel"`; `AjustarFilaArriba` coloca la semana con su posición real.
- 31/10/2026 · S2: Visitas de Android con Ministerio fuera de los `ScrollView` (lista virtualizada) y panel Datos fijo.
- 31/10/2026 · S3: `VisitasPage` carga Territorios al abrir su pestaña (`_territoriosPendientes`) y mide `Visitas.Territorios`. Se probó y se revirtió una reestructuración de la tabla (sin mejora medible).
- 31/10/2026 · S15: `SincroAlmacen.Asegurar` rehace los disparadores en una sola transacción; `SincronizacionRed` anota `Error.Sincro.Iniciar`.
- 31/10/2026 · `ScrollExteriorPagina`: el Calendario desactiva y restaura el scroll exterior de WPF-UI sin pisar a otras páginas.
- 31/10/2026 · Publicada la v2.1.2 (GitHub) e instalada en el PC; móvil pendiente de conectar.
- 31/10/2026 · S14: `CanalArchivosSincro.PublicarPendientesAsync` (solo escribir) y `ServicioSincro.VaciarPendientesAsync` sin leer a los demás ni reintentar si no hay nada.
- 31/10/2026 · S5: `SincroAlmacen.MarcaCambios` y marca por conexión y en el canal por carpeta (consulta forzada cada 30 s).
- 31/10/2026 · Errores: `RegistroErrores` (Windows: `App.OnStartup`; Android: `MainApplication`). Prueba con `SCCOSMOS_PRUEBA_ERROR=1`.
- 31/10/2026 · S4: `SincronizacionPaginas` muestra el aviso `AvisoCambios` de `MainWindow` en lugar de recargar.
- 31/10/2026 · Instalación del PC: la carpeta (sincronizada) tenía restos de una instalación autocontenida de junio (`hostfxr.dll`…) que impedían arrancar; 245 archivos movidos a `%LOCALAPPDATA%\SCCosmos\copia_instalacion_20261031`. Si vuelve a fallar con «Failed to load hostfxr.dll», revisar sobrantes .dll en la raíz.
- 31/10/2026 · Atasco de la carpeta: `CanalArchivosSincro.CompactarAsync` ya no hace retroceder `ArchivoSeqEscrito`, ignora los dispositivos desmarcados y conserva como mucho `VentanaCarpeta` (2.000) cambios ya publicados (quita lotes antiguos si pasa de 1 MB); `EscribirPendientesAsync` no publica lo anterior a la ventana (`SincroAlmacen.ObtenerUltimoSeq`). Límite: un dispositivo que se quede más de ~2.000 cambios atrás y solo use la carpeta se pone al día por la red (antes tampoco llegaba a lo reciente).
- 01/11/2026 · Cierre de Windows: `MainWindow_Closing` llamaba a `Close()` dentro del propio evento cuando el vaciado terminaba al instante (InvalidOperationException; desde la 2.1.3 el registro de errores la capturaba, avisaba y la ventana no se cerraba). Arreglo: `await Task.Yield()` antes de seguir.
- 01/11/2026 · Publicada la v2.1.4.
- 01/11/2026 · S16: `CanalArchivosSincro.LeerParesAsync` guarda `ArchivoHuella::<archivo>` (huella de la última línea leída) y relee desde el principio si cambia; la primera vez toma la referencia sin releer. Copia de la BD de la prueba: `%LOCALAPPDATA%\SCCosmos\copia_prueba_S16_20261101`.
- 01/11/2026 · Publicada la v2.1.5.
- 01/11/2026 · S17: `ICanalArchivosSincro.ListarConFirmasAsync` (tamaño:fecha de cada archivo; `CanalArchivosPc` con `DirectoryInfo`, `CanalArchivosMobile` con `SyncFolderService.ListarConFirmas`, una sola consulta SAF); `LeerParesAsync` no lee los archivos cuya firma no cambió (relectura de seguridad cada 2 min) y anota `Carpeta.Lectura` en Perf solo cuando lee (enganche `CanalArchivosSincro.Medicion`). Probado en el PC y en el emulador `sccosmos_test` (carpeta de prueba `Documents/PruebaSCCosmos`, elegida con un enganche temporal por adb ya retirado).
- 01/11/2026 · Publicada la v2.1.6.
- 01/11/2026 · S6, 1.ª parte: `DatabaseHelper.ReemplazarActividadPersona` (guardado de la ficha de persona) ya no borra y reinserta toda la actividad: borra solo los meses que ya no están, actualiza los que difieren (compara SQLite con `IS NOT`, con los mismos tipos que al guardar) e inserta los nuevos; un mes repetido sigue fallando por UNIQUE. Prueba de equivalencia con el método antiguo (copiado de git) sobre dos copias de la base, en un proyecto desechable en `%TEMP%\prueba_s6`: mismo resultado final en 10 casos.
- 01/11/2026 · Publicada la v2.1.7.
- 01/11/2026 · S6, 2.ª parte (Personas): `ActualizarPersonaDesdeVisitas` ya no borra y reinserta la instantánea del mes; el nuevo `ReemplazarInstantaneaMes` actualiza la que hay (conserva su Id) y reproduce el resto: borra las duplicadas, borra la actividad que colgara de ella (como hacía la cascada) y, sin ficha raíz, borra las del mes sin crear otra. Prueba de equivalencia (bloque antiguo de git contra el nuevo, dos copias de la base, `%TEMP%\prueba_s6_personas`): 6 casos y tablas completas iguales.
- 01/11/2026 · Publicada la v2.1.8.
- 01/11/2026 · S6, 3.ª parte (Territorios, Windows): `GuardarTerritoriosImportados` reutiliza los registros de la congregación en orden de Id (el i-ésimo importado ocupa el i-ésimo existente; los que sobran se borran y los que faltan se añaden al final) y solo actualiza lo que difiere; se conserva el resto del comportamiento (fecha de creación por nombre, `NombreVinculado` en blanco, `FechaEliminacion` nula). Prueba de equivalencia sobre dos copias (`%TEMP%\prueba_s6_territorios`): 10 casos y tabla completa iguales y en el mismo orden.
- 01/11/2026 · Publicada la v2.1.9.
- 01/11/2026 · S6, 4.ª parte (programa de la visita, Windows): `ReemplazarProgramaMesVisita` (PDF) e `ImportarProgramaVisita` (al reemplazar) reutilizan las filas del mes en orden de Id y solo actualizan lo que difiere; se conserva lo demás (sin transacción y mismo total en el PDF; transacción y modo añadir en la importación). Única diferencia, a propósito y solo en errores: el PDF lee la lista de eventos antes de tocar la base, así un fallo al leerla ya no borra el mes. Prueba de equivalencia (`%TEMP%\prueba_s6_programa`): 12 casos y tabla completa iguales y en el mismo orden.
- 01/11/2026 · Publicada la v2.1.10.
- 01/11/2026 · S6, 5.ª parte (asambleas, Windows): `GuardarProgramaAsamblea` (partes y organigrama) y `GuardarReunionPrecursores` (sesiones y, dentro de cada una, sus partes) reutilizan las filas en orden de Id con los nuevos ayudantes `IdsEnOrden` y `BorrarFilasSobrantes`; las partes de precursores reutilizadas quedan sin `ReunionId`, como las insertadas. Efecto visible: en Android, la lista de asignaciones de todas las asambleas (ordenada por Id) ya no cambia de orden al guardar una asamblea en el PC. Prueba de equivalencia (`%TEMP%\prueba_s6_asambleas`): 14 casos y tabla de semanas iguales y en el mismo orden.
- 01/11/2026 · Publicada la v2.1.11.
- 01/11/2026 · S6, RSC: analizado y sin cambios (tablas vacías y sin tráfico desde el 19/10).
- 01/11/2026 · Bloque 4, 1.ª parte: nuevo `SincroDiagnostico` (SincroCompartido), enganchado al registro de errores de cada app (`App.OnStartup` y `MainApplication`). 21 `catch` vacíos del motor ahora anotan los errores inesperados sin cambiar el comportamiento: `ServicioSincro` 11 (red, carpeta y vaciado), `SincroAlmacen` 5 (incluido `AplicarLote`, lo recibido de otros dispositivos), `SincroConfiguracion.Cargar` 1 (configuración dañada) y `CanalArchivosSincro` 4. Filtra cortes de red y cancelaciones y anota como mucho 1 vez cada 10 min por sitio. Sin tocar: los de cierre (`Detener`, `Desconectar`, `Dispose`), uno que ya captura solo cancelaciones y los de los conversores de PDF. Prueba del filtro (`%TEMP%\prueba_diag`): 12 casos; PC 60 s y emulador 40 s sin errores ocultos.
- 01/11/2026 · Publicada la v2.1.12.
- 01/11/2026 · Bloque 4, 2.ª parte: `RegistroErrores.AnotarSilencioso` (Windows; 1 apunte cada 10 min por sitio). 12 `catch` de `DatabaseHelper` (copia inicial de la base, 3 parches de datos, 5 de la fusión de duplicados, programa PDF, datos extra de congregación y semanas de asamblea) y 11 de `SincronizacionMobile` (inicio, creación del servicio y del canal por carpeta, migración, aplicar, guardar configuración, reiniciar y vaciado) anotan sin cambiar el comportamiento. Se dejan los de lecturas, migraciones de esquema que fallan a propósito y limpieza. Nota: `RepararActividadPersonas` ejecuta `PRAGMA foreign_keys=OFF` dentro de una transacción, donde SQLite lo ignora; las conexiones de la app mantienen las claves ajenas activas.
- 01/11/2026 · Publicada la v2.1.13.
- 01/11/2026 · S21 (autorizado): en `FusionarYBorrarDefinitivo` el traspaso de actividad solo mueve los meses que no tiene la persona que se conserva (`NOT EXISTS` con `lower(trim(Mes))` y `trim(AnioServicio)`); en los repetidos se queda el suyo. Prueba (`%TEMP%\prueba_s21`): bloque antiguo de git contra el nuevo, con el mismo borrado en cascada de la fusión, en 5 casos; sin actividad huérfana.
- 01/11/2026 · Publicada la v2.1.14.
- 01/11/2026 · Bloque 5 (S10): `publicar_version.ps1` publica Windows en limpio con `-r win-x64 --self-contained false -p:PublishReadyToRun=true -o` (misma carpeta de salida). Medido con el recorrido de medición, 3 rondas alternas: arranque —12 %, bloqueos —18 %, primera apertura —3 %; ZIP —30 % (sin las piezas de otros sistemas). Las librerías nativas (SQLite, SkiaSharp, WebView2) y `selenium-manager.exe` pasan a la raíz; Selenium 4.45 lo encuentra ahí (prueba con su propia búsqueda). En las instalaciones existentes queda la carpeta `runtimes` antigua, sin efecto.
- 01/11/2026 · Publicada la v2.1.15.
- 01/11/2026 · S13b: `CalendarioPage.xaml` (TablaRuta) recicla filas (`VirtualizingPanel.VirtualizationMode=Recycling`) y solo reserva 6 filas fuera de la vista por cada lado (`CacheLengthUnit=Item`, `CacheLength=6,6`). La lógica de ir a la semana calcula la posición con los datos y ajusta con la fila real visible (compatible con filas recicladas). Medido con el recorrido (ReadyToRun, 2 rondas) y comprobado con capturas y automatización de Windows.
- 01/11/2026 · Publicada la v2.1.16.
- 01/11/2026 · S9 analizado con marcas temporales (retiradas después): en Circuito, Asambleas y Correspondencia los datos tardan menos de 10 ms; el coste es construir y dibujar la página. Sin cambios.
- 01/11/2026 · S22: `DatabaseHelper.AplicarParchesDeDatos` comprueba antes con una sola lectura (`HayParchesPendientes`: un recorrido de Personas y los duplicados de recomendaciones) y solo lanza los UPDATE/DELETE si hay algo que corregir; si la lectura falla, se aplican como antes. Se descartó espaciarlos cada 5 minutos porque retrasaría la limpieza de recomendaciones duplicadas. Probado con un banco de consola (`%TEMP%\prueba_parches`) sobre copias de la BD con el texto exacto de las dos versiones, y con el recorrido completo sobre la base real (30 pantallas, sin errores).
- 02/11/2026 · Publicada la v2.1.17.
- 02/11/2026 · Bloque 7: `SincroPruebas` (banco del 16/10, excluido de git) vuelve a compilar y a pasar. Cambios: excluye los conversores (iText); usa el `CanalArchivosPc` real de Windows; copia la base de `%LOCALAPPDATA%` (o la ruta dada) con la API de copia de SQLite; desactiva el descubrimiento UDP de sus dispositivos (antes se anunciaban en la red); da por sincronizados A/B/C al arrancar (si no, el intercambio inicial de 23.167 cambios tapaba las pruebas 1—6); borra sus copias al terminar. Nuevas: 12 (compactación ajena, S16) y 13 (ráfaga de 2.600 cambios; no reproduce el atasco original). Descartado con un experimento que `MarcaCambios` no detecte escrituras de otra conexión (5/5 con y sin pool).
- 02/11/2026 · Uso: `dotnet run --project SincroPruebas -c Release` (13/13, unos 2 min). Ejecutarlo antes de publicar cualquier cambio en `SincroCompartido`.
- 02/11/2026 · Bloque 7: el banco pasa al repositorio (autorizado; se quita `SincroPruebas/` del `.gitignore`, sin datos personales). `Herramientas\probar_sincro.ps1` lo ejecuta si cambió el código de la sincronización desde la última vez que pasó (huella SHA-256 de lo que compila, sin conversores ni el número de versión) y `publicar_version.ps1` no publica si falla, antes de tocar nada (`-SinPruebas` para emergencias). `Herramientas/` sigue fuera del repositorio.
- 02/11/2026 · `publicar_version.ps1` guardado con BOM: sin él, PowerShell 5.1 leía mal sus acentos y los mensajes de commit (`Versión`) y el pie de las notas de cada release salían con caracteres raros. Corregido para las próximas versiones; los anteriores se quedan como están.
- 02/11/2026 · Banco: prueba 14 (atasco real: archivo de más de 2 MB y un dispositivo abandonado; la posición publicada no retrocede y lo posterior llega) y 15 (dispositivo nuevo por red, con datos idénticos a A al terminar). Con el atasco original reproducido a propósito, la 14 falla.
- 02/11/2026 · Banco: corregida una inestabilidad de la prueba 12 (fallaba 2 de cada 11 rondas). Daba un cambio por publicado cuando el archivo crecía, pero D también añade líneas con sus confirmaciones, y a veces se le detenía antes de publicar; no era un fallo del motor. Ahora espera a `ArchivoSeqEscrito`: 20 rondas seguidas sin fallos y sin la huella de S16 sigue fallando. `SINCRO_SOLO=10,11,12` ejecuta solo esas pruebas.
- 02/11/2026 · S23: `ServicioSincro.EmpujarAsync` devuelve si quedan más lotes y espera a la confirmación del anterior; `BucleEmpujeAsync` vuelve a los 100 ms (`PausaPuestaAlDiaMs`) mientras un dispositivo se pone al día. Android: `ActualizacionPaginasMobile.ProgramarAlertas` agrupa el recálculo de alertas.
- 02/11/2026 · Publicada la v2.1.18.
- 02/11/2026 · Publicada la v2.1.18. Instalada también en el móvil real: arranca sin errores y no existe `sccosmos_errores.log` (ningún error registrado desde que hay manejador global).
- 02/11/2026 · S2b: `VisitaDetallePage.xaml` (`ListaPersonas`): cada casilla de mes usa un `TapGestureRecognizer` en su `Border` en vez de un `Button` transparente, sin el `Grid` envoltorio ni el `HorizontalStackLayout` del mes. `MinimumHeightRequest=45` conserva la altura que imponía el botón (44 dp + 1 de margen). Eliminado el `ActividadMes_Tapped` antiguo, sin uso. Probado en el móvil real: cada casilla abre su mes (primera, última y recicladas), al cerrar se sigue en la lista, y foto y nombre abren la persona.
- 02/11/2026 · Publicada la v2.1.19.
- 02/11/2026 · Publicada la v2.1.19.
- 02/11/2026 · S25 hallado con un diagnóstico temporal en el móvil real (no publicado y ya retirado): la fusión se simuló sobre copias y la base real solo se leyó. Comparación móvil-PC con huella de todas las filas: 37 de 39 tablas idénticas y todos los recuentos iguales.
- 02/11/2026 · S25, fases 0 y 0b: `SincronizacionMobile.NuevaSincroActiva` vale `true` desde el inicio del proceso y `AutoSyncService.AsegurarRegistroDeCambios` ya no crea el registro antiguo. Comprobado en el móvil real antes de publicar. Comparación celda a celda de las dos tablas que diferían: 4 celdas de 551, ver S26 y S27.
- 02/11/2026 · Publicada la v2.1.20.
- 02/11/2026 · S26: `SincroAlmacen.EscribirFila`, `RestaurarBinario` y `RepararBinarios`; pruebas 16 y 17 del banco, que primero fallaron con el motor anterior. S27: fila reenviada desde el PC.
- 02/11/2026 · Publicada la v2.1.21.
- 02/11/2026 · S20: `TerritoriosImportados` compartido y `GuardarVinculoAutomatico` en `VisitasPage`; pruebas 18 y 19. Medido sobre la base real: de 957 vínculos, 110 se habrían perdido al reimportar.
- 02/11/2026 · Publicada la v2.1.22.
- 02/11/2026 · S28: `GuardarConfiguracion` en Windows y Android, sin escribir si el valor no cambia.
- 02/11/2026 · Publicada la v2.1.23.
- 02/11/2026 · S6, RSC: `RscGuardado` compartido, también sin reescribir `RSC_Reuniones` si no cambia; pruebas 20, 21 y 22 del banco, que fallaron simulando la regla anterior.
- 02/11/2026 · Publicada la v2.1.24.
- 02/11/2026 · S29: `SaltarIds` en `SincroAlmacen`, solo en Android; pruebas 23, 24 y 25 del banco, que fallaron con el motor anterior, y 26.
- 02/11/2026 · Publicada la v2.1.25.
- 02/11/2026 · S6, importación del programa en Android: reutiliza las filas del mes, como Windows. S11, S12 y poda de borrados: analizados y sin cambios.
- 02/11/2026 · Publicada la v2.1.26.
- 02/11/2026 · S29 comprobado en el móvil real. S30: servicio de JW Hub con `specialUse`, `OnTimeout` y topes de tiempo.
- 02/11/2026 · Publicada la v2.1.27.
- 02/11/2026 · Fase 2 de la retirada y S19: `EsquemaBase`; un dispositivo nuevo no intenta adoptar una base que no hay; Configuración guarda la sincronización también al salir por el menú; pruebas 27 y 28.
- 02/11/2026 · Publicada la v2.1.28.
- 02/11/2026 · S31: lectura incremental de la carpeta, tamaño sin leer y añadir sin reescribir en Android; prueba 29.
- 02/11/2026 · Publicada la v2.1.29.
- 03/11/2026 · JW Hub, primera pasada real con S30: 03:00—07:08 (248,8 min), 788 personas, mediana de 14 s por persona, 0 incidencias y cierre limpio. El límite de 6 h ya no aplica; acortarla depende de S11.
- 03/11/2026 · S32: requisito, salud delicada y crédito; bloque antiguo de cálculo sin uso retirado (230 líneas en Windows, 110 en Android). Comparado el cálculo nuevo con el antiguo sobre datos reales: sin crédito, solo cambian 2 regulares, cuyas horas anteriores a su inicio ya no suman.
- 03/11/2026 · Incidente con un arnés de pruebas (ver al final): datos de prueba publicados al móvil con la identidad del PC; reparado, móvil y PC idénticos fila a fila.
- 03/11/2026 · Publicada la v2.1.30.
- 03/11/2026 · S34 a S38 (ver Hallazgos). Comprobado con las páginas reales de Windows sobre una copia de la base, sin motor: el cambio en la ficha se ve en la última visita, la anterior queda igual tras importar la siguiente, 13 parejas fusionadas sin perder actividad y con la asignación redirigida, y una congregación reimportada pasa de 20 a 36 personas con actividad. La consulta real de Android, ejecutada sobre la base con su SQL: mismas filas. Limitación: lo que se decide en la ventana de importar se guarda antes de congelar la visita anterior, así que esa visita recoge esas correcciones.
- 03/11/2026 · Publicada la v2.1.31.
- 03/11/2026 · Fusionadas 14 fichas duplicadas en la base real (S36), con copia previa; 42 cambios para publicar al abrir la app. S42, S43 y S44, encontrados al revisar por qué unas tarjetas decían precursor regular en quien no lo es. Comprobados sobre los 7.583 PDF y frente a las horas de la base.
- 03/11/2026 · Publicada la v2.1.32.
- 04/11/2026 · `PruebasWindows`, S33 y S40.
- 04/11/2026 · Publicada la v2.1.33. Siguiente: piloto visual del bloque 6 en una pantalla, con antes y después; la fase 1 de la retirada, desde el 09/11.
- 07/11/2026 · v2.1.34: las pruebas de Windows entran en la publicación (`probar_reglas.ps1`); en un equipo nuevo, los parches de datos ya no fallan por la tabla de recomendaciones; las pruebas escriben su registro de errores junto a su base.
- 07/11/2026 · Bloque 6: piloto de Inicio aprobado. Los estilos pasan a `Recursos/Tema.xaml` sin cambiar un píxel. Ojo con `ui:Card`: con `HorizontalAlignment`/`VerticalAlignment` distinto de `Stretch` dibuja su fondo al tamaño del contenido e ignora `Width` y `MinHeight`.
- 07/11/2026 · Publicada la v2.1.35.
- 07/11/2026 · Bloque 6: Personas renovada y aprobada. Nuevos recursos comunes en `Tema.xaml`: `MargenPagina`, `PanelTarjeta`, `EtiquetaCampo`, `ContenidoDesplegable`. Filtros a 36 px, fotos en círculo (antes `ClipToBounds` las dejaba cuadradas), acciones discretas. Visto al medir: las fotos se decodifican a tamaño completo para un círculo de 40 px (667 fotos, media 10 KB, máxima 1 MB); mejora pendiente, sin urgencia.
- 07/11/2026 · Publicada la v2.1.36.
- 08/11/2026 · Bloque 6: Visitas, marco común y pestaña Ministerio. Título «Visita a …», pestañas y grupos con colores del tema, botones con icono en lugar de emojis, buscador de WPF-UI, fotos en círculo y acciones como en Personas. Cabeceras de mes completas: meses, Sexo y Baut. +1*, Terrs. 11→6*, Acción 9→7*. Horas de auxiliares en `#4BA3E3` (el `#0078D4` no se leía). Las demás pestañas solo cambian de margen; en Programa algunas direcciones pasan a dos líneas a 1.180 px, revisar al renovarla.
- 08/11/2026 · Publicada la v2.1.37.
- 08/11/2026 · Bloque 6: Visitas, pestañas Programa y Notas. Programa: columnas actividad/dirección de 2,2*/2* a 1*/2*, con lo que la dirección vuelve a caber en una línea y las filas son más bajas; botones con icono en lugar de emojis y de colores fijos. Notas: las alertas pasan del rosa `#FFCDD2` con texto negro a fondo rojo oscuro del tema con borde rojo, mediante un estilo con `DataTrigger` sobre `EsAlerta`. `FondoRespuesta` y `ColorTextoRespuesta` de `NotaVisita` quedan sin uso. La bandera indica el estado: contorno gris o rellena y roja. Cursor de texto fijado, porque con fondo semitransparente WPF lo pintaría negro.
- 08/11/2026 · Publicada la v2.1.38.
- 08/11/2026 · Bloque 6: Visitas, Información y Grupos. Solo colores del tema y el contenido alineado con el título; se mantienen los colores con significado (bloques y barras).
- 08/11/2026 · Publicada la v2.1.39.
- 08/11/2026 · Bloque 6: Visitas, Territorios, Contabilidad y S-303. Colores del tema; se mantienen los que tienen significado (tarjetas de estado de territorios, borde ámbar de registros pendientes, saldos). Emojis de editar, borrar y guardar cambiados por iconos; en S-303 el único botón principal es «Enviar». El selector de tamaño de letra del editor de correo ya no corta el número: tenía `Height="30"`, menor que su altura natural. Visitas queda completa; Mapa es un navegador incrustado y no lleva cambios.
- 08/11/2026 · Publicada la v2.1.40.
- 08/11/2026 · Bloque 6: nueva herramienta local `Herramientas\tema_xaml.ps1`. Pasa los colores fijos de un XAML a los recursos del tema según su papel (texto, panel, control, borde, divisor), deja los que tienen significado y lista lo que no resuelve. Ruta, Asambleas y Escuelas: títulos en minúscula y márgenes comunes. Sus colores (290 cambios) no llegaron a escribirse en la v2.1.41: la salida de la herramienta se cortó con `Select-Object -First 1` y PowerShell la detuvo antes de escribir. Van en la v2.1.42. En Escuelas, «Volver» lleva icono en lugar de la flecha escrita y «Nueva escuela» pierde el «＋» duplicado.
- 08/11/2026 · Publicada la v2.1.41.
- 08/11/2026 · Bloque 6: segundo lote de Windows. Correspondencia, Configuración, Rendimientos, RSC, Archivo del circuito, Descargas, Tareas y eventos, Circuito, Actividad y la pestaña Nombramientos y bajas de Personas. Colores con la herramienta, que ahora usa `FlyoutBackground` y `FlyoutBorderBrush` dentro de Popup, ContextMenu y ToolTip para que los desplegables sigan siendo opacos. Títulos en minúscula, salvo siglas, y márgenes comunes; glifos escritos (＋ ← ⚙ ⧉) cambiados por iconos; «Guardar perfil» e «Iniciar descargas» como botones principales. Lecciones: no cortar con `Select-Object -First` la salida de un proceso que aún tiene que escribir; comprobar con una segunda pasada que no quedan cambios; en PowerShell `$r` y `$R` son la misma variable.
- 08/11/2026 · Publicada la v2.1.42.
- 08/11/2026 · Bloque 6: tercer lote, 18 ventanas y diálogos. La principal va sin captura, porque arrancaría la sincronización: el usuario debe revisar su panel de alertas. `Herramientas\Capturas` gana el modo «Ventana:», con datos de prueba de la copia; el mapa de coordenadas no se abre porque descarga el mapa. Encabezados de diálogo en minúsculas, también los que pone el código. Corregido el solape de título y explicación en las dos ventanas de sincronización, que compartían fila del Grid. La herramienta de colores pone `FlyoutBackground` solo en el panel raíz de cada desplegable; lo de dentro mantiene su relleno.
- 08/11/2026 · Publicada la v2.1.43.
- 08/11/2026 · Bloque 6, Android. `Herramientas\tema_maui.ps1`, la versión MAUI de la herramienta, pasa 1.106 colores fijos de 66 vistas a la paleta de `Diseno.xaml`. Solo convierte dentro del mismo papel y a poca distancia (12 en fondos, 16 en bordes, 30 en textos) y no toca los tintes con significado. Quedan 264 colores con significado y 166 puestos desde C#. La barra de estado y el acento nativo pasan a la paleta; antes llevaban el morado de la plantilla de MAUI. Capturas en el emulador `sccosmos_test` con `Herramientas\android_captura.ps1`: tiene que tener ventana, porque sin ella screencap da negro y la consola del emulador devuelve fotogramas viejos. Sin código de acceso solo se ven Inicio, Calendario, Personas y Configuración.
- 08/11/2026 · Publicada la v2.1.44.
- 08/11/2026 · Mejoras pedidas por el usuario (v2.1.45):
  - Icono del ojo sustituido por una flecha «ir a» (Windows: Inicio y Ruta; Android: Inicio y Calendario, con `Resources/Images/icono_ir.svg` e `ImageButton`). «Ver archivo» usa `Open24`.
  - Android › Visitas › Ministerio: buscador por nombre, nombre común y de JW Hub, sin tildes; busca en todos los grupos.
  - Android › Visitas: abreviaturas bajo la foto. La página usa la barra de Shell (flecha atrás de Android, congregación como título y «Datos») en lugar de la flecha hecha a mano.
  - Android, orientación: `AdaptadorPantalla.AjustarColumnas` decidía con la disposición actual. Tras pasar a cuadrícula en horizontal, al volver a vertical nunca restauraba la lista. Ahora decide con la original. Nueva propiedad `AdaptadorPantalla.AnchoMinimoTarjeta`: Ministerio usa 380, así que pasa a 2 columnas en horizontal y en plegable y no a 3 apretadas.
  - Revisión en vertical, horizontal y plegable de las 13 páginas y de la visita. Rendimientos ya no tapa los filtros en horizontal: cabecera y filtros van dentro de la lista. Cabecera del menú más baja (`CollapseOnScroll` no hace nada en Android). Barra del editor de Correspondencia deslizable. «Actividad» en minúsculas.
  - Pruebas en el emulador con datos inventados: el procedimiento está en `Herramientas\android_captura.ps1`, con la instantánea `datos_prueba`.
- 08/11/2026 · Publicada la v2.1.45.
- 08/11/2026 · Mejoras pedidas por el usuario (v2.1.46):
  - Estadísticas de Inicio: los cursos bíblicos y la media de auxiliares siguen una regla común, `SincroCompartido/ResumenActividadInicio.cs`. Solo cuentan las fichas actuales y los meses con informes de verdad: no futuros y con al menos la mitad de informes del mes con más de los últimos 12. Antes Windows tomaba el último mes con filas (noviembre, sin informes, con 0 cursos). Android usaba también los meses futuros con filas preparadas: 2 auxiliares continuos daban una media de 2 y 0 cursos. Ahora las dos apps dan 106 cursos (ago 2026: septiembre está a medio importar) y una media de 55,2. Android cuenta Betel como Windows (Privilegios «Asesor de Betel» o «Voluntario a distancia») y muestra las medias con un decimal. Hay prueba en `PruebasWindows` (38/38).
  - Diferencias de personas (151/149 ancianos, 1066/1065 publicadores): no era un fallo de sincronización. El PC no se abría desde el 06/11 y no tenía los cambios del móvil (nombramientos de JW Hub y una ficha nueva). Al abrirlo, se igualaron.
  - Widget: cambia de día a las 00:00 con una alarma exacta, `sccosmos.widget.medianoche`, que usa el mismo permiso que los avisos de tareas; también se actualiza si cambia la hora o la zona. El día elegido con las flechas solo vale ese día (`Sccosmos_WidgetDiaElegidoEl`). Tiene diseño nuevo: cabecera con el día y la fecha completa, flechas redondas, filas en tarjetas e iconos vectoriales en `Platforms/Android/Resources/drawable/widget_*.xml` en lugar de ✓, 📍 y +. Comprobado en el móvil.
  - Incidente: al recorrer la lista de Personas del móvil con deslizamientos lentos se abrió un chat de WhatsApp, sin enviar nada. Desde entonces: deslizamientos rápidos y comprobar la app en primer plano.
- 08/11/2026 · Publicada la v2.1.46.
- 08/11/2026 · Mejoras pedidas por el usuario (v2.1.47):
  - Android › Inicio: la tarjeta «Predicación · mes año» tiene flechas (`_mesPredicacion`) que llegan hasta el mes actual y muestra «Este mes», «El mes pasado» o «Hace N meses».
  - Menú: Android también usa iconos de Fluent. Son `Resources/Images/menu_*.svg`, sacados de la fuente de Wpf.Ui con `Herramientas\Capturas` en modo `Iconos`, y `IconoMenuConverter` devuelve la imagen. Windows y Android usan: Circuito Map24, Calendario CalendarLtr24, Asambleas PeopleAudience24, Archivo Archive24 y Actividad History24.
  - Android: Inicio y el Programa de la visita usan el icono de ubicación del widget (`icono_mapa.svg`). Las flechas, editar y borrar usan iconos de Fluent (`icono_anterior/siguiente/editar/borrar.svg`).
  - Android › Visitas › Programa: la lista va agrupada por días (`DiaProgramaUi`), de martes a domingo como en Windows, y se ordena por hora con `MinutosHora`. Las actividades sin uno de esos días van en «Otros días», al final. La actividad sigue la regla de Windows: en el programa antiguo, Comida, Cenar y Dormir eran responsables. Editar y borrar tienen su propia fila (antes se solapaban con el chip y el mapa). Comprobado en el móvil.
- 08/11/2026 · Publicada la v2.1.47.
- 08/11/2026 · v2.1.48: en Android › Inicio, las flechas de día de las actividades pasan a ser un ImageButton redondo con `icono_anterior/siguiente`, como las de la predicación y el widget.
- 08/11/2026 · Publicada la v2.1.48.
- 09/11/2026 · v2.1.49:
  - JW Hub en Android: si no hay cambios, altas, bajas ni traslados, no queda revisión pendiente (`ResultadoAnalisisJwHub.HayQueRevisar`), así que no salen ni la alerta con notificación ni «Revisar» en Personas. Una revisión vacía ya guardada se descarta al cargarla. Los traslados también avisan.
  - Fase 1 de la retirada de la sincronización heredada: fuera `AutoSyncService`, `FusionBaseDatosService`, `DatabaseSyncService.ExportarAsync` y `SyncFolderService.CopiarLocalABaseDatosAsync`, en total 2.683 líneas. Se conservan `MigrarDesdeCarpetaAsync` e `ImportarAsync`. Los avisos de tareas pasan a `TareasAvisoService.IniciarComprobacionPeriodica` (a los 4 s y luego cada 30 s). `RestosSincroAntigua.BorrarUnaVez` borró en el móvil 125,6 MB, según `sccosmos_perf.log`.
  - S41: `JsonImportAnalysisService.ObtenerCamposCambiados` ya no cuenta como cambio un nombramiento o un servicio vacíos en la tarjeta.
  - Pruebas: en el emulador cargado con `-snapshot datos_prueba`, `adb install` se cuelga, también sin streaming. Se probó la Release en el móvil antes de publicar: arranca sin errores.
- 09/11/2026 · Publicada la v2.1.49.
- 09/11/2026 · v2.1.50:
  - Limpiezas autorizadas, con copia en `%LOCALAPPDATA%\SCCosmos\copia_antes_de_limpieza_20261109`:
    - Dispositivo fantasma `ed873906…` (las pruebas del 03/11): fuera de `SCCosmos_SincroPares` y `SincroEstado` del PC, y su `cambios-*.jsonl` se movió a la copia. En los móviles lo olvida `RestosSincroAntigua.OlvidarDispositivoFantasma` al arrancar.
    - S39, reapuntadas por el nombre de JW Hub: 342→2293 (dos), 397→2299, 389→2483 y 192→2371.
    - S39, sin asignar (0): Partes 4651 (713), 4665 (182), 5371 (715), 5373 (766), 5637 (414), 5788 (72) y 5800 (705); ProgramaVisita 1 (531); ProgramaVisitaV2 2 y 5 (511, «Morales, Ana Belén» en `copia_base_carpeta_20261102`), y 10 y 19 (957).
    - Quedan registrados 17 cambios para sincronizar.
  - El «+» de la predicación pasa a ser un lápiz, en Inicio y en el widget. `HorasDialogActivity.ExtraFecha` abre la ventanita en el mes que se está viendo.
  - Tiempo de AEMET (`TiempoAemetService`):
    - Fuente: los XML públicos por municipio, sin clave; por horas para 3 días y por tramos hasta 7.
    - El municipio sale de `Resources/Raw/municipios_ine.csv` (diccionario del INE de 2026).
    - Lugar: el salón de la visita de martes a domingo (`DatabaseHelper.ObtenerVisitaParaTiempo`); si no, la ubicación guardada, sacada con el geocodificador.
    - Dónde se ve: en Inicio, una tarjeta antes de las actividades que sigue al día elegido; abajo en el widget, 6 horas.
    - En cada hora salen los mm de lluvia, y la probabilidad del día va arriba (AEMET la da por tramos de 6 horas).
  - Avisos de Meteoalerta (CAP): se leen el RSS y los avisos de la provincia del sitio, y el polígono dice si afectan al punto.
    - Una notificación por aviso, de hoy a pasado mañana (`TiempoAvisosAndroid`), en el canal «Avisos meteorológicos». La esposa no recibe notificaciones, igual que los avisos de tareas.
    - Se revisa cada 2 horas con una alarma inexacta (`TiempoAlarmReceiver`), también con la app cerrada.
    - Los iconos del tiempo son de Fluent: en SVG y como vectores de Android (`Herramientas\Capturas` en modo `Iconos`, carpeta `drawable`).
  - Comprobado en el móvil: hoy Montijo (ubicación, es lunes) con 2 avisos amarillos; mañana, Navalmoral de la Mata (visita).
- 09/11/2026 · Publicada la v2.1.50.
- 09/11/2026 · v2.1.51:
  - El tiempo pasa a ser común: `SincroCompartido/TiempoAemet.cs` (descargas, municipios, avisos y caché). `municipios_ine.csv` va incrustado en las dos apps. Android (`TiempoAemetService`) y Windows (`TiempoPc`) solo deciden el sitio.
  - Windows › Inicio: tarjeta del tiempo antes del programa del día, que sigue al día elegido. Sin visita, usa la ubicación del móvil: el móvil del SC la deja en `Configuracion` (`TiempoUbicacionMovil`, solo al cambiar de municipio), que se sincroniza.
  - Avisos debajo de cada hora o tramo (`HoraTiempo.Avisos` y `TextoAviso`, con «+1»). Arriba solo van los que no caen en ninguna hora visible.
  - Tramos: se rotulan con sus horas («6–12 h», «Todo el día»), llevan la temperatura de AEMET (`dato`) en los de 6 h y una nota explica que AEMET da horas solo hasta pasado mañana. Arreglo: los días con un solo valor sin periodo salían vacíos.
  - Android › Inicio: flechas de día → tiempo → actividades (sin mensaje de vacío) → predicación. Si no se sabe dónde está el móvil, dice el motivo (`ProblemaUbicacion`).
  - Widget: el tiempo va antes de la predicación (que queda abajo del todo). Lleva flechas de horas de 6 en 6 (`Widget_TiempoDesplazamiento` por día) y el aviso debajo de cada hora.
  - Probado: Windows con una copia de la base; Android en el emulador en frío (orden y arranque; el emulador estaba en modo avión). El móvil no estaba conectado.
- 09/11/2026 · Publicada la v2.1.51.
- 10/11/2026 · v2.1.52:
  - Tiempo: debajo de cada hora (o tramo) solo el icono del aviso, del color de su nivel (`AvisoTiempo.NivelIcono`; `icono_aviso_{nivel}` y `widget_aviso_{nivel}`). Fuera los avisos sueltos de arriba, la nota de tramos y el pie «AEMET…» de Inicio. Se ven todas las horas del día (desde las 6, o antes de madrugada) y hoy se colocan en la hora actual.
  - Circuito (Android y Windows): botón del tiempo en cada congregación; despliega los 7 días (`TiempoAemet.ObtenerSemanaAsync`) y, al elegir uno, sus horas. En Windows, detalle de fila (`TiempoCongregacionVista`) y desplazamiento suave de la tabla.
  - Avisos rojos en las congregaciones del circuito (`TiempoAemet.AvisosRojosAsync`, `TiempoAemetService.RevisarAvisosRojosAsync`): cada 30 minutos (alarma 4812; la de 2 horas, 4810, se cancela) y al abrir Circuito. Son alertas de la app (`TiempoRojo`) y su notificación lleva «Marcar como leída» (`TiempoAvisoLeidoReceiver`). Probado en real: aviso rojo por lluvias en Jarandilla de la Vera, notificado a las 23:57 del 09/11.
  - Descargas de AEMET con If-Modified-Since (304 si no hay cambios; el RSS de avisos pesa unos 118 KB) y caché escrita de golpe.
  - Windows: el «+» de predicación pasa a lápiz (ya editaba el día). Capturas: `Página:Desplegar=n` y `Página:Pulsar=Botón*n`.
  - Ojo en pruebas: abrir la app con `Abrir` la reinicia y Android retira sus notificaciones (motivo 5).
- 10/11/2026 · Publicada la v2.1.52.
- 10/11/2026 · v2.1.53 (el usuario es daltónico: la gravedad no puede ir solo en el color):
  - Icono de aviso: triángulo relleno con 1, 2 o 3 puntos de gravedad debajo (`icono_aviso_{nivel}`, `widget_aviso_{nivel}`); en Windows, los «●» de `AvisoTiempo.Puntos` bajo el icono.
  - Al pulsar una hora con aviso se explica (`AvisoTiempo.Detalle`, `HoraTiempo.TextoAvisos`): ventana en Inicio y Circuito (Android y Windows); en el widget, mensaje breve (acción `aviso_tiempo`, `TextoAvisosCorto`).
  - Títulos del tiempo sin «TIEMPO ·» (widget, Inicio y Circuito de Windows).
  - Circuito (Android): al elegir un día, las horas vuelven al principio (hoy, a la hora actual).
- 10/11/2026 · Publicada la v2.1.53.
- 10/11/2026 · v2.1.54:
  - S-13 en Excel con el formulario oficial (`ConvertidorS13.ConvertirRegistroExcel`): cabecera «Núm. de terr.», parejas «Asignado a» con «se asignó / se completó» debajo (las columnas propias de la derecha no cuentan) y todas las hojas (años de servicio). Da una fila por asignación para que la pestaña Territorios cuente cada vuelta; solo la última puede quedar abierta (la que pasa de una hoja a otra con la misma persona se une; si sigue otra persona, se descarta). El tablero sigue igual (primera hoja). Antes este Excel daba 0 territorios.
  - Navalmoral (3004): 111 territorios y 375 asignaciones; año 2026: 84 trabajados; año 2027: 26 trabajados, 45 en curso, 12 caducados, 21 sin trabajar >1 año y 7 >2 años. Probado sobre una copia de la base; en la real aún no está importado (Visitas › Territorios › Importar PDF / Excel).
  - Prueba nueva en PruebasWindows con un S-13 inventado (42/42).
- 10/11/2026 · Publicada la v2.1.54.
- 10/11/2026 · v2.1.55:
  - Correo en Android: `Email.ComposeAsync` fallaba siempre en Android 11+ («no tiene ninguna aplicación de correo»): faltaban las `<queries>` de correo (logcat: `AppsFilter … -> com.google.android.gm BLOCKED`). Añadidas: SENDTO mailto, SEND message/rfc822 y el paquete de Gmail.
  - Acciones de la visita y el S-303 pasan por `CorreoService` (Gmail directo con la cuenta JW; si no, la app de correo), como Asambleas. `CorreoService`: copia (Cc), cuerpo HTML como texto con formato (`Html.FromHtml`) y adjuntos copiados a `cache/correo` (el FileProvider de MAUI solo comparte la caché; se borran a los 2 días).
  - Probado en el emulador: antes salía el aviso; ahora Gmail recibe `SEND message/rfc822` con asunto y cuerpo, sin bloqueos. Los adjuntos no se pudieron probar ahí (los datos de prueba no tienen documentos ni plantilla S-302).
- 10/11/2026 · Publicada la v2.1.55.
- 10/11/2026 · v2.1.56:
  - Android › Correspondencia con pestañas como Windows: «Visitas a congregaciones» / «Asambleas» (`BotonPestana`, azul la elegida) y una sub-pestaña por categoría (fila deslizable) en lugar del desplegable. Asambleas en el orden de Windows; el resto, de visitas.
  - «Nuevo mensaje al circuito» (`MensajeCircuitoPage`, como `EnviarMensajeWindow`): asunto, texto (a HTML), adjuntos y destinatarios agrupados por sección (casilla por sección, Todas/Ninguna, aviso de las que no tienen correo). Se prepara en Gmail con `CorreoService` (todas en «Para», como Windows).
  - Probado en el emulador con secciones y congregaciones inventadas (@example.org) en su base de prueba, restaurada después. Para copiar su base: `exec-out run-as … cat` leyendo bytes, y subirla por /data/local/tmp.
- 10/11/2026 · Publicada la v2.1.56.
- 10/11/2026 · v2.1.57:
  - «Nuevo mensaje al circuito» sin asunto, texto ni adjuntos (el usuario los escribe en Gmail): solo destinatarios por sección y «Abrir Gmail con estos correos».
  - Remitente @jwpub.org: `CorreoService.CuentaJw` (Preferences `Correo_CuentaJw`, por dispositivo; no va a la base ni se sincroniza). Se pide en «Nuevo mensaje» (Indicar/Cambiar, y al abrir Gmail si falta); los demás correos no preguntan nada nuevo. Si está guardada, todos los correos a Gmail llevan el extra `fromAccountString` (clave del ComposeActivity de AOSP UnifiedEmail; no oficial y sin comprobar en el Gmail actual: el emulador no tiene cuentas).
  - Probado en el emulador con datos inventados. Lección: la restauración de su base de prueba en la v2.1.56 (y en esta) no llegó a disco porque `adb emu kill` cerró el emulador antes de escribirla; limpiada en un arranque aparte (queda solo la 999, sin correo ni secciones). Antes de `emu kill`: `adb shell sync`, y comprobar en el siguiente arranque.
- 10/11/2026 · Publicada la v2.1.57.
- 10/11/2026 · v2.1.58:
  - Remitente @jwpub.org: el extra `fromAccountString` sí funciona en el Gmail actual (lo comprobó el usuario en su móvil).
  - Windows › Inicio › Predicación: flechas de mes como en Android (`_mesPredicacion`; «este mes / el mes pasado / hace N meses»; la de avanzar, apagada en el mes actual). El lápiz abre `VentanaPredicacion(dia)` en el mes que se ve (hoy o su último día).
  - Tiempo desde las 00h: AEMET quita del primer día los tramos pasados (la elaborada a las 14:55 trae hoy desde las 07h; la de anoche, de 00 a 23). `DescargarAsync(conservarHoras)` añade a la nueva lo que solo traía la anterior (`ConservarHorasPasadas`, por dato y periodo; lo nuevo manda) y lo guarda en Latin-1, como llega, así que pasa de una descarga a la siguiente. 5 comprobaciones nuevas en PruebasWindows (47) y prueba de punta a punta con una descarga real en una caché aparte. Lo de hoy ya no se recupera: se verá desde la próxima previsión.
  - Medido: los XML de AEMET por municipio son Latin-1 y la app los lee bien; su `<provincia>` trae «Cáceres» en UTF-8 dentro del Latin-1 («CÃ¡ceres»), pero no se muestra en ningún sitio.
  - Pendiente de valorar: el tercer día de la previsión por horas solo trae de 00 a 06h y se enseña así (sin completar con los tramos del archivo diario).
- 10/11/2026 · Publicada la v2.1.58.
- 10/11/2026 · v2.1.59:
  - Corrige la v2.1.58: las cuatro tarjetas del tiempo (Inicio de Windows y Android, `TiempoPc` y Circuito de Android) tenían un filtro «desde las 6» (`h.Hora >= (esHoy ? Math.Min(6, horaActual) : 6)`) que no vi porque el `.Where` iba en otra línea, y le dije al usuario que no filtraban. Quitado: todas las horas desde las 00h; hoy se sigue abriendo en la hora actual. El widget no filtraba (empieza en la hora actual o a las 08h y sus flechas llegan a la primera hora).
  - El último día por horas (00–06h) se completa con los tramos del diario; el que ya ha empezado se recorta (`Recortar`: «7–12 h», «12–24 h»). 3 comprobaciones nuevas sin red, con una caché aparte (50). Visto en Windows con una copia de la base (borrada).
- 10/11/2026 · Publicada la v2.1.59.
- 10/11/2026 · v2.1.60:
  - «Tajo y Alagón» es la zona de AEMET de Navalmoral de la Mata (la única del circuito dentro; medido con los polígonos de la caché). Venían de «avisos donde vas a estar» (hoy, mañana y pasado). Por decisión del usuario, esa notificación solo es de avisos naranjas y rojos (los amarillos se ven en el tiempo) y dice el sitio como las rojas: «Aviso naranja por lluvias» / «Navalmoral de la Mata · mañana, 12:00–23:59»; la zona, al final del detalle.
  - Pueblos del territorio (móvil y Windows, por decisión del usuario): `SincroCompartido/PueblosTerritorio.cs`, en Configuracion «Tiempo_Pueblos_{código}» = «ine|lat|lon;…» (se sincroniza; sin tocar tablas). Coordenadas de OpenStreetMap al añadir (como las direcciones); sugerencias por el código postal de las direcciones de sus publicadores (su provincia, sin el del salón); buscador (`TiempoAemet.BuscarMunicipios`, `ProvinciaDe`).
  - Tiempo de Circuito: fila con el pueblo del salón y los suyos (icono, máx/mín del día elegido y aviso); al tocar uno, su tiempo. Botón «Pueblos» (Android `PueblosTerritorioPage`; Windows `PueblosTerritorioWindow`). Avisos rojos del móvil: también sus pueblos, «Navalmoral de la Mata (Talayuela)» si no llega al salón.
  - Probado: 57 comprobaciones (7 nuevas); Windows con una copia de la base (borrada); Android en el emulador (está en modo avión: sin AEMET ni mapa, se probó el camino sin coordenadas); OpenStreetMap desde el PC con el código de la app. La limpieza del emulador con `sync` sí persistió.
- 10/11/2026 · Publicada la v2.1.60.
- 11/11/2026 · v2.1.61:
  - Windows: botón «Actualizar a vX» en la barra de título, junto a la campana, cuando hay versión nueva en GitHub. Al pulsarlo se descarga si hace falta y se cierra por el camino normal (`MainWindow_Closing`: envía lo pendiente, aplica la preparada y vuelve a abrir). Se mira al arrancar (como antes, con su pregunta si la automática está desactivada) y cada 6 h con la app abierta (solo el botón; con la automática se prepara en silencio).
  - El PC del usuario tiene la actualización automática activada (`actualizaciones.json` = {"Auto":true}): la nueva se aplicaba al cerrar sin avisar, por eso no veía nada.
  - No se probó abriendo la ventana principal (arrancaría la sincronización con la identidad real): compila sin avisos y 57/57.
- 11/11/2026 · Publicada la v2.1.61.
- 11/11/2026 · v2.1.62:
  - Atraso de horas en el mes (decisión del usuario: mes a mes): `SincroCompartido/RequisitoHoras.cs`. Requisito 50 h; 40 h la esposa si a final de ese mes tiene 40 años o más (Configuracion «FechaNacimientoEsposa», sincronizada; sin fecha no se crea la clave). Lo que toca hasta hoy = requisito × días terminados / días del mes (hoy no pide su parte). Textos: «Vas X h por detrás · faltan Y h» (naranja), «Vas al día · faltan Y h», «Requisito cumplido (50 h)»; meses pasados «Cumplido (50 h)» / «Faltaron X h para las 50».
  - En la tarjeta de predicación de Windows y Android (bajo el mes) y en el widget (segunda línea de la fila de predicación). Fecha de nacimiento de la esposa en Configuración (Windows: tarjeta «Datos del circuito»; Android: con «Quitar»).
  - Widget: la hora actual del tiempo, con fondo `widget_celda_actual` (#2E343D: el de Inicio, #1E2228, no se ve sobre la tarjeta del widget). No se pudo ver en el emulador (modo avión y sin municipio en su base); la predicación del widget sí (se añadió el widget a su pantalla de inicio).
  - 69/69 comprobaciones (12 nuevas). Windows visto con una copia de la base (borrada).
- 11/11/2026 · Publicada la v2.1.62.
- 11/11/2026 · v2.1.63:
  - Página «Avisos» (solo móvil y perfil del SC, decisión del usuario): `SincroCompartido/AjustesAvisos.cs` en Configuracion (se sincroniza): «Avisos_CCA» = activo|día|hora, «Avisos_S303Domingo» = activo|hora, «Avisos_Tiempo», «Avisos_Alerta_{tipo}» = activa|días. Sin nada guardado, como antes (90/42/14/60/30 días, tiempo activo, recordatorios nuevos apagados).
  - Recordatorios con hora: `RecordatoriosVisitaService` + `RecordatoriosVisitaScheduler` (alarma exacta si se puede; si no, aproximada). CCA = el día elegido dentro de los 7 anteriores al martes de la visita; S-303 = domingo de la visita (no en las de SCS). Una vez por visita (Preferences «Avisos_RecordatoriosAvisados»), hasta 12 h tarde. Se reprograma al arrancar, al reiniciar el móvil, con la revisión diaria de alertas y al cambiar la página. Son del SC como la lista de alertas (sin perfil, también).
  - Plazos y activación en la lista de Android (`AlertasMobileService`) y en la campana de Windows (`MainWindow`). Alertas meteorológicas desactivadas: sin notificaciones del tiempo ni avisos rojos en la lista (el tiempo sigue con sus triángulos). Hora de la revisión diaria (Preferences «SCCosmos_HoraAlertas», del móvil; antes no se podía cambiar).
  - Probado en el emulador de punta a punta: visita inventada la semana siguiente y aviso del CCA a los 3 min; llegó «Quedar con el CCA · …» (alarma aproximada: ~1 min de margen) y la siguiente pasó al S-303 del domingo. Su permiso de notificaciones estaba denegado: se concedió para la prueba y se volvió a denegar; base y preferencias restauradas. Sus preferencias están en `com.companyname.sccosmos.mobile_preferences.xml`. 74/74 comprobaciones (5 nuevas).
- 11/11/2026 · Publicada la v2.1.63.
- 15/11/2026 · v2.1.64:
  - Iconos del menú del móvil (`IconoMenuConverter`, SVG con `Capturas Iconos`): «Avisos» = Alert24 (no tenía); RSC = Briefcase24 (era PeopleTeam24, casi igual que PeopleAudience24 de Asambleas), también en Windows.
  - Fuera la alerta «S-303 pendiente» (Android, campana de Windows y página Avisos; `AjustesAvisos.Alertas` sin S303): lo recuerda el aviso del domingo.
  - Tareas (móvil y Windows): tarjeta compacta e igual de alta (título y fechas en una línea cada uno; iconos 🔁/👫; sin descripción, aviso ni «Completada»: lo dicen la casilla y la opacidad).
  - Avisos de tarea compartidos en `SincroCompartido/AvisosTarea.cs` (los dos formularios): + 2 h, 2 días, 1 semana, 2 semanas y 1 mes. Tareas nuevas sin «Todo el día», con la hora en punto siguiente (antes, sin hora se guardaba 00:00).
  - Móvil, «Guardar» tapado: el teclado (modo Pan de MAUI) tapaba la mitad de abajo; medido en el emulador (los toques caían en el teclado). Solo en `TareaEdicionPage`: `AdjustResize` al aparecer y el modo anterior al salir, `SafeAreaEdges="All"`, «Guardar» también en la barra y el teclado se cierra al tocar fechas, horas, desplegables o interruptores. `SafeAreaEdges` solo no bastaba.
  - Widget: el desplazamiento horizontal del tiempo no es posible (RemoteViews solo admite colecciones verticales); siguen las flechas. Pendiente de lo que quería añadir el usuario («Los…», mensaje cortado).
  - 75/75 comprobaciones. Probado en el emulador (base restaurada) y Windows con una copia de la base (borrada).
- 15/11/2026 · Publicada la v2.1.64.
- 15/11/2026 · v2.1.65:
  - Predicación: `RequisitoHoras.Estado` («Vas 1,7 h por detrás · faltan 35 h») sustituido por `Diferencia` (texto con signo «+4», «−2,5» o «±0», y el signo): este mes, frente a lo que toca hasta hoy; meses pasados, frente al requisito. Lo pidió el usuario: «(+4, -2,5)», sin las horas que faltan.
  - Widget: junto a las horas, «30 h (+6,7)  ·  4 CBs» (SpannableString: color y tamaño 0,87); fuera la segunda línea `fila_predicacion_estado`. Tarjetas de Inicio (móvil y Windows): en la línea de debajo («−8,3 h», 14, negrita), porque al lado no cabe (Windows: tarjeta de 308 px; móvil: ~214 dp junto a las flechas). Verde #7ED889, naranja #FFB74D, gris si ±0. Windows: ToolTip con el requisito.
  - 75/75 comprobaciones (las de horas, adaptadas). Probado en el emulador (−23,3, +6,7, −15 y el widget; base restaurada) y en Windows con una copia de la base (borrada).
- 15/11/2026 · Publicada la v2.1.65.
- 15/11/2026 · v2.1.66 (puntos 1, 2, 3 y 5 de la petición; el 4, Calendario con tareas, va en la siguiente):
  - Programa de la visita (móvil): al abrir la pestaña en plena visita, `IrAlSiguienteEventoAsync` baja al primer evento que aún no ha empezado (hoy o, si no queda, un día siguiente; mismo criterio que el widget) y lo pone amarillo 1 s. La lista va dentro de un ScrollView: la posición se saca de la vista de Android (`OffsetDescendantRectToMyCoords`). Sin ninguno por delante, a la cabecera de hoy.
  - Widget: «(Jonatán)»/«(Rebeca)» (`NombreSC`/`NombreEsposaSC`) en vez de «(SC)»/«(esposa)»; otro nombre (acompañante, «Joni»), tal cual (antes cualquier otro salía «esposa»).
  - Widget y tareas: `ActualizarTodos` al guardar, borrar o completar una tarea en el móvil y 2 s después de recibir datos de otro dispositivo (antes solo en OnSleep, a medianoche y cada 2 h). Probado en el emulador: tarea completada en la app → fuera del widget.
  - Ministerio sin «Mes de referencia». Móvil: buscador en la fila del grupo; cada persona tiene una tira de 12 meses (`MesesCuadrosMinisterio`) que se arrastra (ScrollView horizontal: un deslizamiento dentro de la lista vertical se lo quedaba el RecyclerView en cuanto se movía en vertical); 12 cuadros fijos enlazados por posición; el ancho para que quepan 6 se pone tras la maquetación (en mitad de ella no se aplicaba, medido) y la tira empieza al final. `EsInactivo` sigue mirando los 6 últimos. Windows: las personas, siempre del mes de la visita; las flechas solo mueven las 6 columnas (`_mesesAtrasMinisterio`) y la cinta muestra el intervalo.
  - 75/75 comprobaciones. Probado en el emulador con datos de prueba (programa, nombres, tarea; base restaurada) y Windows con una copia de la base (borrada).
- 15/11/2026 · Publicada la v2.1.66.
- 15/11/2026 · v2.1.67 (punto 4 de la petición):
  - Calendario con tareas (móvil y Windows), botón «Tareas». `SincroCompartido/FechasTarea.cs`: días de cada tarea en un intervalo (un día, rango con fecha fin, o repetición diaria/semanal/mensual/anual hasta la fecha fin, contada desde el inicio: la mensual del 31 vuelve al 31) y el texto de la fila («☐ dom 15 · 17:00 · Llamar a Pedro»; varios días, «lun 16 – vie 20»; hecha, ☑ y opacidad 0,5).
  - Lista: las tareas de cada semana (lunes a domingo; solo la primera fila, no las paralelas). Móvil: fila nueva en la tarjeta de la semana, se rellenan en `CargarElementosDesdeBase` (al volver de editar se recarga solo). Windows: `RowDetailsTemplate` del DataGrid (`SemanaCalendario.TareasSemana`); el clic en la tarea marca `Handled` para no abrir también la semana.
  - Mes: puntos bajo el número del día y las tareas bajo/junto a los eventos de cada semana; en el móvil, la vista de mes va ahora en un ScrollView. Pulsar una tarea abre su edición en las dos apps.
  - El botón se recuerda en el móvil (Preferences `Calendario_MostrarTareas`, local); en Windows, estático mientras la app está abierta (no en Configuracion, que se sincroniza).
  - Capturas: `Pulsar=` admite varios botones con «+» (herramienta local, no versionada).
  - 84/84 comprobaciones (9 nuevas de FechasTarea). Probado en el emulador (tareas de prueba con el perfil de la esposa; base restaurada) y Windows con una copia de la base (borrada).
- 15/11/2026 · Publicada la v2.1.67.
- 15/11/2026 · v2.1.68:
  - Tarjeta de predicación (Inicio): el adelanto/atraso junto a las horas, como en el widget. Windows: `Run`s en `TxtHorasMes` dentro de un `Viewbox` (DownOnly) con margen antes del botón; fuera `TxtEstadoHoras`. Móvil: `FormattedText` (diferencia al 65 %), fuera `LblEstadoHoras`; si la línea se parte (alto > 1,9 líneas), la letra baja un 6 % por vez (`_escalaHoras`, mínimo ~0,62).
  - Windows, Ministerio: fuera la cinta de meses (flechas e intervalo de la v2.1.66). Arrastre sobre las columnas de mes (1-6) de `TablaVisitas`: >12 px empieza, un mes por ancho de columna (derecha = anteriores), captura del ratón y cursor SizeWE; al soltar, `Handled` y no se abre la ficha. Recargas encadenadas con `_recargarMinisterio`. Solo con acceso completo. Sin probar con el ratón (la herramienta de capturas no arrastra).
  - Windows, Editar persona: ventana de 980 de alto con `MaxHeight` = área de trabajo; la columna de datos en un ScrollViewer y las notas de 110. Actividad: ordenada por año de servicio y mes (`OrdenarActividad`, con `Move`, conservando la fila elegida) al cargar, al añadir, al cambiar el mes (desplegable) y al terminar de editar el año; fuera «Los cambios se aplican/guardan…».
  - Crédito de los regulares: `RequisitoPrecursor.TextoCreditoComputable` = «(lo que computa)» con el tope de 55 (`HorasComputables` − horas). Windows: columna estrecha junto a «Crédito». Móvil: junto a la casilla del editor del mes y en el resumen de la ficha («Crédito: 20 (15)»).
  - 88/88 comprobaciones (4 nuevas del crédito). Probado en Windows con una copia de la base (borrada) y en el emulador (tarjeta y editor del mes sin guardar; base restaurada). Capturas: `Ventana:FormularioPersonaWindow:Precursor|Id=n[:Pestaña]` (local).
- 15/11/2026 · Publicada la v2.1.68.
- 15/11/2026 · v2.1.69 (formulario web del programa, fase 1; el usuario eligió: servido desde su PC, sin nube; OpenStreetMap ahora y Google después; más adelante, Raspberry o el móvil):
  - `SincroCompartido/ProgramaWeb.cs`: lo enviado (JSON v1: reuniones, comidas, alojamiento, predicación por franja con hasta 2 personas por responsable y faceta/lección, pastoreo hasta 3, asuntos) → `EventoProgramaVisita` como el PDF + asuntos aparte; límites de textos y cantidades. Claves en Configuracion `ProgramaWeb_Codigo|Recibido|Aplicado_{congregación}_{mes}`; código secreto de 128 bits. `EventoProgramaVisita` pasa a su propio archivo (el banco excluye `Importador*.cs` por iText).
  - `SincroCompartido/ServidorProgramaWeb.cs`: HTTP mínimo sobre TcpListener, solo 127.0.0.1 (portable a Android/Raspberry): GET/POST `/programa/{código}`, lo demás 404; cabeceras ≤16 KB, cuerpo ≤128 KB, un envío cada 3 s por enlace, CSP (solo el propio servidor y photon.komoot.io). `programa_web.html` (recurso incrustado): móvil primero, secciones plegables, autoguardado en localStorage, buscador Photon (OSM) centrado en el salón.
  - Windows: `ProgramaWebPc` arranca el servidor (puerto 47320) en MainWindow; enlace con la dirección de `tailscale status` (`ProgramaWeb_Direccion`). VisitasPage › Programa: «Enlace para los ancianos», aviso «Programa recibido» (con asuntos) y «Pasar al programa» (resumen + `ReemplazarProgramaMesVisita`; sin lugar, el del salón). `EventoProgramaVisita` y `ReemplazarProgramaMesVisita` guardan ya latitud/longitud.
  - Alojamiento: solo con «Sin alojamiento» en el calendario no se pregunta. Pastoreo: «Visita de pastoreo», responsable SC.
  - 103/103 comprobaciones (15 nuevas: conversión y servidor real en un puerto de prueba). Probado en el navegador con un servidor de prueba (Capturas `ServidorProgramaWeb:código:mes`, local) y una copia de la base (borrada). Funnel: falta que el usuario lo active en Tailscale (`tailscale funnel --bg 47320`).
- 15/11/2026 · Publicada la v2.1.69.
- 15/11/2026 · Funnel activado por el usuario: `https://desktop-792pf3k.tail34f457.ts.net` → 127.0.0.1:47320 (`tailscale funnel --bg 47320`, queda puesto).
- 16/11/2026 · v2.1.70 (formulario web: mejoras pedidas por el usuario):
  - Vista para tableta y PC (`programa_web.html`): desde 760 px, más ancho, reuniones/comidas/pastoreo en dos columnas, salidas en una línea (franja · hora · lugar), «Con Jonatán» y «Con Rebeca» lado a lado y todo desplegado; desde 1180 px, índice fijo de los apartados.
  - Datos de la congregación ya puestos (`ProgramaWebPc.DatosVisitaJson`: `salon`, `horaEntreSemana`, `diaFinDeSemana`, `horaFinDeSemana`, de `Congregaciones`): horas de las reuniones de entre semana y fin de semana, lugar = dirección del salón (con coordenadas) y día del fin de semana fijo (sin él en la base, se elige sábado/domingo). Lo guardado vacío no pisa estos valores.
  - Comidas sin hora (13:30 al pasarlas al programa, como el PDF). Predicación solo con las personas: la hora y el lugar de cada salida van en Reuniones («Salidas a predicar»); el JSON no cambia (siguen en su franja). «Usar este lugar en todas las reuniones y salidas».
  - Sin predicación el viernes por la mañana (`ProgramaWeb.Franjas`, 7); de envíos antiguos se salta esa franja sin perder las siguientes y no se repiten franjas. Pastoreo solo de miércoles a domingo (también al convertir). `ProgramaWeb.Hora`/`Dia` públicos.
  - 105/105 comprobaciones (2 nuevas). Probado en el navegador (móvil, tableta y PC) con el servidor de prueba de Capturas (admite ya un 4.º campo con el código) y una copia de la base (borrada). `.openchamber/` excluido en `.git/info/exclude` (capturas del navegador, no se suben).
- 16/11/2026 · Publicada la v2.1.70.
- 16/11/2026 · v2.1.70 instalada también en el móvil real (llevaba desde la v2.1.56): arranca en 0,5 s, sin errores nuevos (18 líneas antiguas en `sccosmos_errores.log`).
- 16/11/2026 · v2.1.71 (medio día libre, pedido por el usuario):
  - Configuración (Windows y Android, tarjeta global junto a los datos de la esposa): «Medio día libre», de miércoles a viernes, mañana o tarde (`ProgramaWeb.OpcionesMedioDiaLibre`, clave `MedioDiaLibre` en Configuracion, se sincroniza). Sin elegir vale el viernes por la mañana (lo que ya hacía el formulario); la clave solo se escribe al elegir, para que un valor por defecto no pise el del otro dispositivo.
  - Formulario: vuelven las 8 salidas (también el viernes por la mañana). En la del medio día libre, aviso en Reuniones y en Predicación («se puede programar, pero ellos no estarán»), sin grupos para asignar a nadie; la ayuda de Predicación lo dice.
  - `ProgramaWeb.AEventos(json, medioDiaLibre)`: en esa franja no se pasa a nadie con el SC ni con su esposa; con hora, la salida queda con la nota «Medio día libre». «Pasar al programa» usa el de Configuración (`ProgramaWebPc.MedioDiaLibre`).
  - 107/107 comprobaciones (2 nuevas y 1 actualizada). Probado: Configuración de Windows con la herramienta de capturas (`ConfiguracionPage`) y el formulario en PC y móvil, sobre una copia de la base con «Jueves tarde» (borrada).
- 16/11/2026 · Publicada la v2.1.71.
- 16/11/2026 · v2.1.71 instalada en el móvil real: sin cierres ni errores nuevos; al mirar estaba delante el escritorio (no se tocó la pantalla).
- 16/11/2026 · v2.1.72 (formulario web y Configuración, pedidos por el usuario):
  - Formulario: sin el texto de inicio; A/SM fija en viernes; nueva «Reunión con los precursores» (miércoles o sábado, tipo «Reunión de precursores»); sin la «Reunión para la predicación» del viernes; sin «La hora y el lugar de salida se ponen en Reuniones»; el botón dice «Enviar».
  - Configuración (Windows y Android): «Comidas con la congregación», un botón por día de miércoles a domingo (☑/☐; en Windows además Primary/Secondary, en Android atenuado). Clave `DiasComida` («Jueves,Sábado»; «Ninguno»; sin guardar, todos), escrita solo al pulsar. En Hospitalidad del formulario solo salen esos días.
  - `ProgramaWeb.AEventos(json, medioDiaLibre, diasComida)`: A/SM siempre el viernes; precursores solo miércoles o sábado; fin de semana solo sábado o domingo; la reunión del viernes para la predicación se ignora; comidas solo de esos días. «Pasar al programa» usa `ProgramaWebPc.DiasComida()`.
  - 110/110 comprobaciones (3 nuevas y 1 actualizada). Probado: Configuración de Windows (herramienta de capturas), la del móvil en el emulador (se pinta y se guarda; su base usa WAL: para leerla hay que copiar también `sccosmos.db-wal`) y el formulario en PC sobre una copia de la base con «Jueves,Sábado» (borrada).
- 16/11/2026 · Publicada la v2.1.72.
- 17/11/2026 · v2.1.73 (formulario web: archivos y S-61; el usuario eligió S-21 por grupos, guardar en el Archivo del circuito y caducidad a los 15 días; la S-61, «lo que pienses que es mejor»: dentro del formulario):
  - `SincroCompartido/ArchivosProgramaWeb.cs`: tipo → subcarpeta (S-21 por grupos en `S-21\G1…G20`, como lee ConvertidorS21; «s21» para todas juntas o un ZIP/RAR, que se guarda tal cual), nombres seguros (sin rutas, sin `<>:"|?*` ni nombres reservados), solo documentos, imágenes y comprimidos, 50 MB por archivo y 1 GB por visita, «(2)» si el nombre ya existe, resumen por tipos.
  - `ServidorProgramaWeb`: GET/PUT/DELETE `/programa/{código}/archivos[/{tipo}/{nombre}]`; el PUT se escribe a disco según llega (temporal `.subiendo`, 15 min de margen) y se renombra al terminar; los rechazos con cuerpo de hasta 1 MB lo leen antes de contestar (si no, el navegador ve un corte en vez del 415/404). Evento `ArchivosCambiados`.
  - Formulario: 6 «Nombramientos y bajas» (nombre + 4 tipos), 7 «Archivos» (10 tipos; subida al momento, de uno en uno, con porcentaje; tipo y tamaño comprobados antes) y 8 «Preguntas de la S-61» (las 15 de su página 2; sin N/A en la 1, 2, 10 y 12). `ProgramaWeb.PreguntasS61`, `RespuestasS61`, `Nombramientos`.
  - Windows: `ProgramaWebPc.CarpetaArchivos` = `{Archivo del circuito}\1 - 2 - S-303 y S-2\{n} - {congregación}\Archivos de los ancianos\{Mes año}` (sin archivo, `%LOCALAPPDATA%\SCCosmos\Archivos de los ancianos`); el enlace caduca 15 días después del domingo de la visita (`Caducidad`). Pestaña Programa: nombramientos, «S-61: n de 15 · k con «No»» con «Ver respuestas» (ventana con desplazamiento) y panel «Archivos de los ancianos» con «Abrir carpeta».
  - 123/123 comprobaciones (15 nuevas). Probado: subidas reales al servidor de prueba (cada una en su carpeta; `.exe` → 415), el formulario en PC y la pestaña Programa de SCCosmos sobre una copia de la base con un Archivo del circuito temporal (borrada). Herramienta de capturas: la pestaña se pide por su x:Name (`TabPrograma`).
  - Pendiente, a decidir con el usuario: rellenar la S-61 oficial en PDF (es rellenable: 55 casillas `900_1…900_55`, 14 en la página 1 y 41 en la 2) y guardar en `Documentos\2 - ESP-BA-01\1 - Congregaciones\Visita N\{orden} - {congregación}` en vez de en el ARCH.
- 17/11/2026 · Publicada la v2.1.73.
- 17/11/2026 · v2.1.74 (pedido por el usuario):
  - Formulario: la S-61 pasa a ser un archivo más («s61», carpeta `S-61`, primero en Archivos); fuera «Nombramientos y bajas» y «Preguntas de la S-61» con su código (`PreguntasS61`, `RespuestasS61`, `Nombramientos`: el texto de las preguntas ya no está en el repositorio). «Visitas de pastoreo» → «Pastoreo»; «Archivos» es el apartado 6.
  - Enlace desde el Calendario: «Enviar documentación» crea (o reutiliza) el enlace y cambia `$_ENLACEDOCU` en el asunto y en el cuerpo (en el cuerpo como `<a href>`, `ProgramaWeb.EnlaceHtml`); `ConfirmarEnvioWindow` lo muestra con «Copiar enlace». Botón 🔗 en las semanas de visita con la documentación ya enviada (`SemanaCalendario.VisibilidadCopiarEnlace`). Al copiar (Calendario, ventana de envío o Programa de la visita) solo sale «Enlace copiado en el portapapeles» (`ProgramaWebPc.CopiarEnlace`).
  - Móvil: «Enviar documentación» (Acciones de la visita) también cambia `$_ENLACEDOCU`, con el código de Configuración (o uno nuevo, que llega al PC al sincronizar) y la dirección que guardó el PC (`ProgramaWeb.ClaveDireccion`, ahora compartida); si aún no la sabe, pregunta «Enviar sin enlace / Cancelar».
  - 122/122 comprobaciones (3 de la S-61 quitadas, 2 nuevas). Probado: la ventana de envío y el Calendario con la herramienta de capturas, el formulario en PC y una S-61 subida al servidor de prueba (va a `S-61`).
- 17/11/2026 · Publicada la v2.1.74.
- 18-19/11/2026 · Desde otro PC (commits 9956a9d, b2f77c2 y 7164bfe, sin versión publicada; traídos a este PC el 21/11 sin conflictos): comidas por congregación (columna «Comidas» en Circuito), servidor del formulario elegible (los enlaces antiguos van al nuevo con 302), lo enviado pasa solo al programa salvo cambios a mano (huella del programa), borrador en el PC mientras rellenan, aviso en el móvil al enviar, Tailscale vigilado (PC y móvil), archivos de los ancianos siempre en `%LocalAppData%\SCCosmos`, buscador de direcciones con Google Maps (Places API New) o TomTom a través del PC (topes diarios) y comprobaciones en el formulario (todo obligatorio salvo lo marcado como opcional). 165 comprobaciones.
- 21/11/2026 · v2.1.75 (pedido por el usuario):
  - Visitas: pestaña «Agenda» (tras Programa) con los puntos a tratar del formulario, numerados y con cuándo se enviaron (o si aún es borrador); salen del aviso verde de Programa.
  - Formulario: «Acompañante (opcional)» en cada visita de pastoreo; la visita que se empiece pide persona, día, hora y dirección (sin día se perdía al pasar al programa); en cada salida (no en el medio día libre), al menos un publicador con cada uno («Añadid al menos un publicador»).
  - Paso al programa (`ProgramaWeb.AEventos`): alojamiento a las 22:00 (como el PDF; antes sin hora), comidas siempre a las 13:30 y, en el pastoreo, «Acompañante: …» en las notas.
  - 167/167 comprobaciones (2 nuevas). Probado: la Agenda con la herramienta de capturas y las comprobaciones del formulario en PC, sobre una copia de la base con un envío de prueba (borrada).
- 21/11/2026 · Publicada la v2.1.75.
- 21/11/2026 · v2.1.76 (pedido por el usuario): el acompañante de cada visita de pastoreo es obligatorio («Falta el acompañante»; solo la descripción es opcional) y Visitas tiene una pestaña «Reuniones» (tras Agenda) para la asistencia a las reuniones, de momento vacía («Pendiente de programar»). 167/167 comprobaciones; probado con la herramienta de capturas y en el navegador.
- 21/11/2026 · Publicada la v2.1.76.
- 22/11/2026 · v2.1.77 (pedido por el usuario): los archivos del formulario van separados por quién los prepara: Coordinador (S-61, grupos de predicación y otros archivos), Secretario (S-21 por grupos, S-88, cuentas de la congregación y del comité de mantenimiento, datos de contacto) y Superintendente de servicio (S-13, S-28, territorios variados y exhibidores). «Grupos de predicación» es un tipo nuevo y obligatorio (carpeta «Grupos de predicación»). Esa separación y ese archivo no estaban en ninguna versión de GitHub. Se quita la comprobación de la v2.1.75 de al menos un publicador con cada uno en cada salida: «grupos de predicación obligatorios» se refería a este archivo. 168/168 comprobaciones (1 nueva); probado en el navegador con una copia de la base (borrada).
- 22/11/2026 · Publicada la v2.1.77.
- 22/11/2026 · v2.1.78 (pedido por el usuario):
  - Tareas, en el móvil y en el PC: «Para» en lugar de «Compartir con…»: «Para mí», «Para los dos» o «Solo para Rebeca/Jonatán». Esta última deja la tarea a nombre del cónyuge, sin compartir, con las columnas de siempre (CreadaPor y Compartida): la ven y la avisan también las versiones antiguas. Regla en `SincroCompartido/TareasConyuge.cs`.
  - Botón «☐/☑ Ver las tareas de …» en Tareas, solo si el cónyuge lo permite en Configuración («☑ Permitir que … vea mis tareas»; claves `TareasVisiblesConyuge_SC` y `_Esposa`, sincronizadas; sin marcar, no se ven). Enseña lo que ve el otro (sus tareas y las compartidas); se pueden editar. Los avisos, el widget y el calendario siguen con las propias y las compartidas. Las tareas siguen llegando a los dos móviles, como antes: el permiso decide lo que enseña la app.
  - La esposa ya no cambia a «Personal» la categoría de las tareas de él que edite (compartidas o vistas).
  - Aviso personalizado: «Personalizado…» al final de la lista, con número y unidad (minutos, horas, días o semanas; de 1 minuto a 1 año), en el mismo campo AvisoMinutos (las versiones antiguas lo enseñan igual). En las de todo el día sigue contando desde las 00:00.
  - Android: los botones «Cancelar» y «Aceptar» de los selectores de hora y fecha no se veían (el tema oscuro forzado los pintaba con colorPrimary #101216 sobre fondo oscuro); ahora se pintan de #4BA3E3 (`Platforms/Android/SelectoresFechaHora.cs`). Comprobado en el emulador antes y después.
  - 170/170 comprobaciones (2 nuevas). Probado en el emulador (perfil de esposa; la tarea y el permiso de prueba, deshechos) y con la herramienta de capturas sobre una copia de la base con tareas de prueba (borrada).
- 22/11/2026 · Publicada la v2.1.78.
- 22/11/2026 · v2.1.79 (pedido por el usuario):
  - Calendario (PC): botón «Descargar los archivos de los ancianos» (flecha abajo, junto al 🔗) en las visitas con archivos recibidos. Copia lo subido, con sus subcarpetas (S-21\G1, S-61…), a «Archivos de los ancianos» dentro de la carpeta que se elija; propone la de la congregación en la última «Visita N» de Documentos › … › 1 - Congregaciones. Lo ya descargado igual no se repite (`ArchivosProgramaWeb.Copiar`).
  - Formulario: «Coordinador», «Secretario» y «Superintendente de servicio» en azul (#0b6fc2).
  - Formulario, pastoreo: hora de 10:00 a 20:00 («La hora, de 10:00 a 20:00»). El acompañante se elige en un desplegable con los ancianos y siervos ministeriales de la congregación que tiene SCCosmos (sin bajas; los ancianos primero). Si no hubiera ninguno, se escribe como antes.
  - Direcciones: Google Maps; si no encuentra nada con calle, TomTom; si tampoco, OpenStreetMap (antes, si Google contestaba sin resultados, la lista se quedaba vacía). Sin claves o sin consultas del día, OpenStreetMap como antes. `ProgramaWebPc.HttpLugares` se puede cambiar en las pruebas.
  - Direcciones: solo salen las que tienen calle o son un sitio concreto: Google por sus tipos (se piden en la máscara de campos), TomTom sin «Geography» y Photon con calle. Un pueblo solo ya no se puede elegir.
  - 173/173 comprobaciones (3 nuevas). Probado en el navegador con una copia de la base (nombres de prueba en los ancianos; borrada) y el Calendario con la herramienta de capturas (un archivo de prueba en `%LocalAppData%\SCCosmos\Archivos de los ancianos`, que no existía; borrado).
- 22/11/2026 · Publicada la v2.1.79.
- 22/11/2026 · v2.1.80 (pedido por el usuario): los archivos de los ancianos se pueden descargar desde cualquier PC, aunque estén en el que sirvió el formulario (que tiene que estar encendido y con SCCosmos abierto). Siguen guardándose solo en `%LocalAppData%\SCCosmos` de ese PC, nunca en el Archivo del circuito.
  - El PC servidor anota en Configuración (clave `ProgramaWeb_Archivos_{congregación}_{mes}`, sincronizada) cuántos archivos tiene y su dirección de Tailscale, al cambiar y al arrancar. En los demás PC, el Calendario enseña con eso el botón de descarga.
  - Nueva petición del servidor del formulario: `GET /programa/{código}/archivos/{tipo}/{nombre}?h=…&f=…`, firmada con HMAC-SHA256 de la clave de sincronización (la que ya comparten los dispositivos; nada nuevo que configurar). Vale 5 minutos y solo para ese archivo. Sin firma o con otra clave, 403; a los 10 fallos en 10 minutos, 429 un rato. La lista de archivos ya se daba con el enlace.
  - Avisos: si el otro PC no contesta («tiene que estar encendido y con SCCosmos abierto») o no acepta la clave.
  - 174/174 comprobaciones (1 nueva: descarga de ida y vuelta con el servidor de prueba: sin firma, con la clave, repetida, con otra clave y caducada).
- 22/11/2026 · Publicada la v2.1.80.
- 23/11/2026 · v2.1.81 (pedido por el usuario): ya se leen las tarjetas S-21 de Azuaga (76 de 76; antes, ninguna). Las saca otro programa (mPDF, A5): sin campos, con las casillas escritas como «☐»/«☒» (DejaVuSans), fechas «dd-mm-aaaa», año «25/26» y algo entre paréntesis delante del nombre. El conversor no las reconocía: las casillas no eran dibujos ni Dingbats y los meses se buscaban más abajo, como en la A4 oficial.
  - Nuevo formato 4 en `ConvertidorS21` (`TarjetaCasillasTexto`, antes que los demás). La cabecera se lee por la etiqueta de cada casilla marcada, pegada o no. Las columnas salen de sus cabeceras y la tabla se lee carácter a carácter, porque la casilla de auxiliar sale pegada a las horas. Se usa el ancho del carácter en la fuente: el calculado con los vecinos sale mal junto a los espacios. «25/26» es el año de servicio 2026, y se quita el paréntesis de delante del nombre.
  - Ese programa solo marca «Mujer». A un anciano o siervo ministerial sin marcar se le pone «Hombre»; a los demás, vacío (el importador no pisa el sexo con vacío).
  - Grupos: además de «G1», «Grupo 1» y, justo dentro de la carpeta S-21, «1», «2», «3» (como las de Azuaga).
  - 176/176 comprobaciones (2 nuevas, con una tarjeta inventada de ese formato hecha con iText y Segoe UI Symbol). Probado con una copia de las 76 de Azuaga (borrada): grupos 24/25/27, sin descartes y dos tarjetas comparadas mes a mes con su PDF.
- 23/11/2026 · Publicada la v2.1.81.
- 23/11/2026 · v2.1.82 (pedido por el usuario):
  - Correspondencia → Visitas a congregaciones: nuevo apartado «Agenda» (Word, .docx) para la agenda de la reunión con los ancianos. En el archivo se pueden usar $_CONGREGACION, $_CODIGO, $_FECHA, $_HORA y $_DIRECCION. Las tres últimas son de la «Reunión de A/SM» del programa; si aún no está, de lo que enviaron los ancianos; sin nada, el viernes. Tiene asunto y cuerpo de correo como los demás apartados, aún sin botón de envío.
  - Visitas: la pestaña «Agenda» va ahora antes de «S-303». «Abrir / editar agenda» hace una copia de la plantilla con las variables puestas, una por visita, en `%LocalAppData%\SCCosmos\Agendas`; lo editado en Word se queda. «Regenerar desde plantilla» pide confirmación. Si la plantilla no se puede leer, no se deja la copia a medias.
  - En la misma pestaña, los puntos a tratar van en campos de texto: los de los ancianos o, si se cambian, los cambiados (clave `ProgramaWeb_AgendaPuntos_{congregación}_{mes}`, sincronizada; «Volver a los de los ancianos»). Al repintar no se guarda nada. Debajo, las recomendaciones pendientes de la congregación (las mismas de S-303).
  - S-303: sin recomendaciones no sale «Carta de nombramientos».
  - 176/176 comprobaciones. Probado con la herramienta de capturas sobre una copia de la base (borrada), con puntos, una recomendación y una plantilla de prueba. La agenda sale con «miércoles 11 de noviembre de 2026 a las 20:00 en …» y la carta no aparece sin recomendaciones.
- 23/11/2026 · Publicada la v2.1.82.
- 24/11/2026 · v2.1.83 (pedido por el usuario): primer paso para ver en la app el combustible y los kilómetros del coche (OBDLink MX+, Opel Astra K de 2016).
  - Móvil → Configuración → «Coche (OBDLink)» → «Probar el coche». Se conecta al OBDLink emparejado (Bluetooth clásico, puerto serie). Solo admite una conexión: la app de OBDLink tiene que estar cerrada. Lo prepara (ATWS, ATE0, ATL0, ATS1, ATH1, ATSP0) y al terminar lo deja con ATD.
  - Solo lecturas (modos 01 y 22) y solo al motor (7DF, 7E0). Combustible: 01 2F, 22 F42F y las de Opel 22 0227, 22 A043 y 22 040F. Kilómetros: 01 A6, 22 F4A6 y las de Opel 22 03BC y 22 043B. También velocidad, km desde que se borraron las averías, tipo de combustible y qué PID estándar da el coche. Las de Opel son de la base abierta OBDb (VauxhallOpel), sin comprobar en el Astra 2015–2022.
  - El informe (✓/✗, valor y respuesta tal cual) se enseña, se puede copiar y se añade a `prueba_coche.txt` (carpeta externa de la app). Permisos nuevos: BLUETOOTH (hasta Android 11) y BLUETOOTH_CONNECT («Dispositivos cercanos», se pide al empezar).
  - Interpretación en `SincroCompartido/PruebaCoche.cs` (comprobada en PruebasWindows); conexión en `Platforms/Android/ConexionObd.cs` y `PruebaCocheAndroid.cs`.
  - 177/177 comprobaciones. En el emulador pide el permiso y avisa sin cerrarse con el Bluetooth apagado y sin OBDLink emparejado. Falta la prueba en el coche.
  - Fuera de esta versión: el cambio sin confirmar de `FormularioCongregacion.xaml` (alto 780 → 880), que no es mío; se apartó para publicar y se dejó como estaba.
- 24/11/2026 · Publicada la v2.1.83.
- 24/11/2026 · v2.1.84 (pedido por el usuario):
  - Windows, «Congregación» (FormularioCongregacion): el cambio sin confirmar del usuario (alto 780 → 880) no bastaba (el contenido pide unos 930). Ahora se ajusta a lo que tiene (SizeToContent, como mucho la zona de trabajo de la pantalla) y con barra si la pantalla es más baja.
  - Windows, enviar la documentación (Calendario): sin documentos subidos también se envía (el correo, sin adjuntos; ya no sale «Faltan documentos»). Los Word van tal cual: se quitó ConvertirAPdfSiEsWord de este envío (sigue en los demás). Confirmar envío se ajusta a lo que tiene (los adjuntos ya no quedan aplastados; cuerpo de 200) y sin adjuntos dice «Sin archivos adjuntos.».
  - Windows: en las visitas «Visita (con SCS)» no sale el botón de enviar la documentación (SemanaCalendario.VisibilidadEnviarDoc).
  - Formulario de los ancianos: notas del SC (clase .nota, icono «i» y borde azul; solo informan) en la reunión con los A/SM, la de precursores (la frase de la esposa, con su nombre y solo si está casado: nuevo dato «casado» = NombreEsposaSC puesto), Predicación y Pastoreo, con los textos del usuario.
  - Formulario → programa (ProgramaWeb.AEventos, nuevo parámetro casado): cada salida programada (con hora o con alguien) va para el SC y para su esposa aunque no vaya nadie; sin esposa, solo el SC (con quien se hubiera puesto con ella). El medio día libre sigue igual (sin responsable, «Medio día libre»).
  - Android, widget: las casillas del tiempo se reciclaban ocultas (una fila por tramos ocultaba las sobrantes y una fila por horas reutilizada no las volvía a mostrar: menos horas y más anchas). Ahora cada casilla se marca visible; con menos de 6, centradas y con el mismo ancho; una sola («Todo el día»), a todo lo ancho.
  - Android, tiempo en coche: primero Google Maps (Routes API, con tráfico; si no, la Directions antigua) y, si falla, TomTom (y una hora con TomTom directamente). Clave de Google: la del móvil o, si no, la del PC (GoogleMaps_ClaveApi, sincronizada; solo se lee). Geocodificación: Google y luego TomTom. Probado con la clave del PC: Routes, Directions y Geocoding la rechazan (sin activar en su proyecto), así que de momento sigue TomTom.
  - 178/178 comprobaciones (tres de la predicación adaptadas y una nueva sin esposa). Capturas de las dos ventanas con la herramienta (copia de la base, borrada) y del formulario en el navegador (tamaño móvil).
- 24/11/2026 · Publicada la v2.1.84.
- 24/11/2026 · v2.1.85 (pedido por el usuario): formulario de los ancianos sin las descripciones de los apartados: «Hora y lugar de la reunión para la predicación de cada salida», la de Predicación («En cada salida, hasta 2 personas…», con el medio día libre y «Tocad una salida…»; se quitó también su línea del JavaScript), la de Pastoreo («Hasta 3 visitas…») y la de Archivos («La S-61 rellenada…»). Quedan las notas del SC, los avisos de «Medio día libre» de cada salida y «Esta semana no hay comidas…» (solo sale sin comidas). Probado en el navegador a tamaño móvil: carga entero y sin errores.
- 24/11/2026 · Publicada la v2.1.85.
- 24/11/2026 · v2.1.86 (pedido por el usuario): el coche en la app (paso 2). La prueba en el coche dio: combustible 01 2F sí (64 %); cuentakilómetros, ninguno; contador 01 31 sí (36.344 km).
  - Compartido (Coche.cs): última lectura en Configuración (Coche_Lectura, sincronizada). Km = los puestos a mano (Coche_KmPuestos, valen desde la siguiente lectura) + lo que avanza el contador 01 31 (Coche_Base). Si el contador baja (averías borradas), se sigue desde los km anteriores; en 65.535 se para y el texto lo dice. JSON con JsonObject (sin reflexión). PruebaCoche.DatosDe.
  - Android: ReceptorCoche (ACL_CONNECTED/DISCONNECTED del Bluetooth del coche elegido en Configuración; cada móvil, el suyo, en Preferences) arranca ServicioCoche (primer plano, connectedDevice; permiso FOREGROUND_SERVICE_CONNECTED_DEVICE). Conecta con el OBDLink (6 intentos en 2 min) y lee 01 2F y 01 31 al empezar y cada 2 min. Para al desconectarse el coche, tras 3 lecturas sin datos o a las 8 h. Si Android no deja arrancarlo desde segundo plano, una lectura suelta (goAsync). Sin el permiso de «Dispositivos cercanos» no se arranca (Android 14 cerraría la app).
  - Configuración del móvil: elegir el Bluetooth del coche, km del cuentakilómetros, «Leer ahora» y la última lectura; sigue «Probar el coche».
  - Inicio (móvil y PC): tarjeta «Coche» («64 % de combustible · 187.512 km» y «Leído hoy a las 16:02 (Jonatán)»), solo si hay lectura.
  - 180/180 comprobaciones (2 nuevas). PC: Inicio con una lectura en una copia de la base (borrada). Emulador: Inicio y Configuración con una lectura metida en su base (luego restaurada idéntica y emulador cerrado); «Guardar km», «Elegir el Bluetooth» y «Leer ahora» avisan sin cerrarse (sin coche ni Bluetooth). Falta probarlo en el coche.
- 24/11/2026 · Publicada la v2.1.86.
- 25/11/2026 · El usuario confirma que la lectura del coche (v2.1.86) funciona perfectamente.
- 25/11/2026 · v2.1.87 (pedido por el usuario): el coche también en el widget. En la cabecera fija, bajo el día: surtidor (widget_combustible, vectorial, #A7AEB8) bajo el icono de la app, «64 % · 187.578 km» en negrita alineado con «Hoy» y «hoy, 8:45» apagado (Coche.TextoWidget). Sin lectura no sale; al tocarla, la app. Tras cada lectura, CocheAndroid llama a SccosmosWidgetProvider.ActualizarCoche (PartiallyUpdateAppWidget: solo esa línea, sin recargar la lista).
  - 180/180 comprobaciones (TextoWidget, en la del coche). Emulador: widget del escritorio con una lectura metida en su base (luego restaurada idéntica y emulador cerrado).
- 25/11/2026 · Publicada la v2.1.87.
- 27/11/2026 · v2.1.88 (fallo avisado por el usuario): el móvil de su esposa no tenía los km hasta guardarlos en él. Causa: la sincronización del móvil solo arranca con la app abierta (App.xaml.cs) y la lectura del coche es en segundo plano, así que su móvil leía sin haber recibido nunca la base del otro.
  - ServicioCoche arranca la sincronización (SincronizacionMobile.Iniciar, que no hace nada si ya está) y al terminar envía lo pendiente (VaciarPendientesAsync, 20 s).
  - Coche.Aplicar cuenta desde lo último que se sabe: la base o, si es más reciente o no hay base, la lectura anterior (km y contador). Los km puestos solo valen si son posteriores a eso. Antes, sin base, se congelaban los km o se volvía a los puestos (km de menos).
  - Coche.Ultima: una lectura sin km se completa con la base de este dispositivo al enseñarla (Inicio del móvil y del PC, Configuración y widget).
  - 181/181 comprobaciones (una nueva con el caso del otro móvil). La primera compilación falló por falta de memoria del PC (una pestaña de Firefox del usuario con 18 GB); la cerró él.
- 27/11/2026 · Publicada la v2.1.88.
- 27/11/2026 · v2.1.89 (pedido por el usuario): coche en reserva.
  - AjustesAvisos: CombustibleActivo y CombustibleMinimo (clave Avisos_Combustible «1|15», sincronizada; de partida, activo y 15 %). Avisos (móvil): tarjeta «Combustible del coche» con interruptor y porcentaje (5 a 50 %, de 5 en 5).
  - Por debajo del mínimo (Coche.EnReserva): widget con el surtidor rojo (widget_combustible_bajo) y «(reserva)» en el texto (no solo el color); Inicio del móvil y del PC con el dato en rojo y «(reserva)»; Configuración, «(reserva)». Aunque el aviso esté desactivado.
  - Aviso (CocheAndroid.RevisarAvisoCombustible): una notificación (canal sccosmos_combustible) cuando la última lectura está por debajo del mínimo; una vez por bajada (Preferences Coche_AvisoCombustibleEnviado) y se rearma al subir 5 puntos (repostar). Como los demás avisos, solo en el móvil del SC (EsHombre). Se revisa tras cada lectura propia, al llegar datos por sincronización (lectura del móvil de su esposa) y al abrir la app; también al cambiar el porcentaje.
  - 182/182 comprobaciones (una nueva: reserva y ajustes). Emulador con una lectura del 12 % (su base, restaurada idéntica; emulador cerrado): Inicio en rojo con «(reserva)», widget con el surtidor rojo y «(reserva)», tarjeta en Avisos. La notificación no se pudo ver: el emulador no tiene perfil de SC.
- 27/11/2026 · Publicada la v2.1.89.
- 27/11/2026 · Plan de los datos de contacto que mandan las congregaciones (aceptado por el usuario): 1) contacto de emergencia en la ficha; 2) en «Importar actividad», un bloque «Datos de contacto» junto a S-21 y S-13 y, tras la página de personas, el paso 2 «Datos de contacto» (Excel, Word y CSV; columnas por su título, con el mapeo recordado por congregación; vínculo por % de parecido del nombre; revisión de lo que hay → lo nuevo); 3) PDF con texto; 4) escaneados con el OCR de Windows (necesita poner el proyecto en net10.0-windows10.0.19041.0: se confirmará antes). Visto en su PC: 65 listas de contacto de unas 20 congregaciones (40 PDF, 20 Excel, 5 Word; 2 escaneadas).
- 27/11/2026 · v2.1.90 (paso 1): Personas.ContactoEmergencia y TelefonoEmergencia (EsquemaBase.AsegurarColumnasNuevas, como RequisitoFijado/SaludDelicada; los guarda el registro raíz). Windows: ObtenerEmergenciaPersona/GuardarEmergenciaPersona, se copian en los traslados, y una fila nueva bajo la dirección en la ficha. Móvil: CamposExtraPersonaMobile + GuardarEmergenciaPersonaMobile, en «Contacto» de la ficha.
  - 183/183 comprobaciones (una nueva: se guarda en la raíz aunque se edite desde una versión del mes) y 34/34 del banco (T31 ampliada: una fila de una versión anterior no las borra y entre dispositivos actuales viajan). Copia de la base real antes del cambio: %LocalAppData%\SCCosmos\copia_antes_de_contactos_de_emergencia_20261127. Captura de la ficha con una persona inventada sobre una copia (borrada).
- 27/11/2026 · Publicada la v2.1.90.
- 27/11/2026 · v2.1.91 (paso 2 del plan de contactos): SincroCompartido/ConvertidorContactos.cs lee Excel (.xlsx, hojas en su orden), Word (.docx: tablas con celdas unidas, una ficha por persona —tabla o bloque de líneas con «Teléfono: …»— o texto con tabulaciones) y CSV (; , o tabulador; UTF-8 o Latin-1). Qué es cada columna: por su título (variantes y plurales; títulos en dos filas; tras «contacto de emergencia», su teléfono y su email) o, sin títulos, por lo que contiene; listas una al lado de otra se separan; filas de títulos repetidas fuera; la misma persona en varias hojas, una vez; teléfonos y códigos postales guardados como número, arreglados. Parecido de nombres sin tildes, orden ni tratamientos («Hno.», «(anciano)»); una letra cambiada cuenta poco (María/Marta, 88 %); una sola palabra, como mucho 60 %; vínculo desde 70 %, seguro desde 90 % si no hay otra persona a 5 puntos («dudosa»).
  - «Importar actividad»: tercer bloque «Datos de contacto» (coge lo último de «Datos de contacto» de los ancianos para esa visita; la ventana se ajusta a su contenido). Tras la página de personas, ContactosWindow (paso 2); con solo la lista, se abre sola y la semana no se marca como importada. «Qué es cada columna» (lo elegido a mano se recuerda por congregación: Configuración «Contactos_Columnas_{código}»), una fila por persona de la lista con la persona más parecida (lista ordenada por parecido), lo nuevo y debajo «antes: …» / «nuevo (no tenía)» / «sin cambios»; casillas para no guardar un campo; marcadas solas las seguras con algo nuevo. DatabaseHelper.GuardarDatosContacto: solo lo marcado y no vacío, la emergencia en el registro raíz, en una transacción; las coordenadas no cambian (como al escribir la dirección en la ficha).
  - Probado con las 24 listas de contacto en Excel/Word del PC (copias; solo recuentos y formas, sin nombres): en las 10 distintas, 783 contactos, 429 vinculados seguros y 33 a revisar; casi todos los demás no se parecen a nadie de la base. Los .xls de Castuera y el .doc de Navalmoral aún no se leen. 204/204 comprobaciones (21 nuevas: formatos, columnas, parecido, vínculo y la ventana guardando en la base). Capturas con datos inventados en .openchamber/screenshots/v291-*.
- 27/11/2026 · Publicada la v2.1.91.
- 28/11/2026 · v2.1.92 (paso 3 del plan de contactos): ConvertidorContactos.Pdf.cs (iText, que ya usaban los dos proyectos) lee los PDF con texto: cada letra con su posición (girada, si la página está de lado), líneas y palabras; columnas en los huecos que no tapa ningún dato, colocadas sin partir los títulos (o entre dos títulos pegados, «Grupo | Email»); la fila de títulos dice qué es cada una; la tabla sigue en las páginas sin títulos; una línea pegada sin nombre (dirección en dos líneas) va con la anterior; sin números de página. Si no son tablas, fichas: un bloque por página, por cada nombre en su margen o por huecos, y se queda lo que saque más personas (sin repetidos). Escaneados (sin texto): se avisa.
  - Fichas (Word y PDF): rótulo con dos puntos sin valor («Grupo:» | valor), rótulo sin dos puntos delante («Dirección Madroño 20», solo con palabras de rótulo: «Privilegio Publicador» no), líneas sueltas tras un rótulo vacío («Emergencia:») son suyas (hasta 5), un email suelto es el suyo, y el nombre sale de su rótulo o de la primera línea suelta. Títulos: «Teléfono pariente/familiar» → teléfono de emergencia; «Contacto» a secas, según lo que trae (teléfonos o nombres). Siempre: el email solo si tiene arroba y el teléfono con 6 cifras o más.
  - Probado con los 24 PDF de listas del PC (copias; solo recuentos y formas): 22 con texto, 1.988 contactos, 1.256 vinculados seguros y 91 a revisar (Mérida-Centro en fichas: 111 y 122 seguras; Montijo, un formulario por página: 38); los 2 escaneados de Ciudad Jardín se avisan. Las listas de Excel y Word, igual o mejor (el Word de Mérida-Centro, de 123 a 135). 209/209 comprobaciones (5 nuevas). Un fallo del programa de diagnóstico enseñó tres textos de las listas (dos nombres y una calle): corregido y avisado al usuario.
- 28/11/2026 · Publicada la v2.1.92.
- 28/11/2026 · v2.1.93: los Excel y Word de Office 97-2003 (.xls, .doc), leídos directamente. El usuario pidió que la app los convirtiera con Office, pero en este PC no hay Office ni LibreOffice (comprobado; se le había dicho «con el Excel y el Word que ya tienes» sin comprobarlo, y se le corrigió). ConvertidorContactos.Antiguos.cs: el archivo compuesto (FAT, DIFAT, directorio y miniflujo; solo los flujos de la raíz), Excel BIFF8 (hojas por BoundSheet; SST con CONTINUE, un texto partido sigue con su byte de anchura; LabelSst, Label, RString, Number, RK, MulRk, Formula + String) y Word 97 (FIB, piezas del Clx de uno o dos bytes por letra en Windows-1252, y las propiedades de párrafo de las páginas FKP: en tabla y fin de fila, para no confundir una celda vacía con el final de la fila; los campos sin su código). Con contraseña o anteriores a 1997: se avisa.
  - Una columna «de nombre» casi sin letras («Hermanos» con números de orden) no es el nombre: por eso los dos .xls de emergencia de Castuera daban 0.
  - Probado con los 4 archivos antiguos del PC (copias; solo recuentos): Castuera 68, 69 y 69 contactos (29, 37 y 37 seguros; dos con contacto de emergencia), Navalmoral .doc 74 (49 seguros; su .docx, 73 y 47). Las 48 listas del PC se leen todas salvo los 2 PDF escaneados: 2.197 vinculadas seguras y 218 a revisar. 211/211 comprobaciones (2 nuevas: un .xls y un .doc hechos byte a byte en la prueba).
- 28/11/2026 · Publicada la v2.1.93.
- 28/11/2026 · v2.1.94: Visitas › Ministerio, botón «Datos de contacto» (junto a «Añadir publicador» y «Generar S-21»): el diálogo se abre en «Datos de contacto» de los ancianos de esa visita (si la subieron) y lleva a la misma revisión (ContactosWindow); al guardar se recargan Ministerio, Territorios y el mapa. El filtro de archivos, en un solo sitio (ContactosWindow.FiltroArchivos). 211/211.
  - S-88 (pedida a la vez): estudiadas las 63 del PC, todas PDF: unas 30 el formulario oficial rellenable (152 campos: «Service Year_n», «n-Meeting_m», «n-Average_m», «n-Average_Total»; bloques 1-2 entre semana y 3-4 fin de semana, de los dos años; mes 1 = septiembre) y unas 33 aplanadas con texto. La pestaña Reuniones de Visitas era solo un aviso. Hace falta una tabla nueva (asistencia por congregación, mes y reunión): propuesta al usuario, pendiente de su permiso.
- 28/11/2026 · Publicada la v2.1.94.
- 29/11/2026 · v2.1.95: asistencia a las reuniones (S-88). Tabla nueva AsistenciaReuniones (congregación, mes «yyyy-MM», «EntreSemana»/«FinDeSemana»; número de reuniones y asistencia total; el promedio se calcula), con permiso del usuario («Crea la tabla»): en Tablas y en AsegurarColumnasNuevas, y viaja con la sincronización (los dispositivos antiguos se la saltan). Copia de la base antes de instalar: copia_antes_de_asistencia_20261129.
  - ConvertidorS88 (SincroCompartido): el formulario rellenable por sus campos (bloques 1-2 entre semana y 3-4 fin de semana; sin año, el del bloque gemelo; el mismo año en los dos lados, la izquierda es el anterior; sin asistencia, la del promedio por las reuniones) y la S-88 aplanada por la posición del texto (partes por «entre semana», «vida y ministerio», «mitad de semana», «fin de semana» o «reunión pública»; columnas por la segunda línea de los títulos, «reuniones», «total» y «semanal», y lo que queda lejos de todas, como el «24» de «septiembre 24», no cuenta; años «2025», «2.025», «2024/2025», «24-25»).
  - Probado con las 63 S-88 del PC (copias, solo recuentos; borradas): se leen 55, sin promedios raros ni meses incompletos. Las 8 que no: 6 de Azuaga (un inventario, no la S-88), el formulario en blanco de Castuera y una de diseño propio.
  - Visitas › Reuniones (antes, un aviso «pendiente de programar»): un año de servicio cada vez, con flechas, como Contabilidad; de septiembre a agosto, reuniones y asistencia de entre semana y del fin de semana, el promedio semanal y, al pie, el promedio mensual del año (el de los promedios, como la S-88). Se guarda al escribir (solo si cambia; vaciar un mes lo quita). Botón «Subir S-88…», que abre la carpeta S-88 de los ancianos de esa visita.
  - Revisión (AsistenciaWindow): cada mes con su año de servicio y, por reunión, lo que quedará y debajo «sin cambios», «antes: …» o «nuevo»; lo que la S-88 trae vacío no borra nada. «Importar actividad», bloque 4 «Asistencia (S-88)»: se elige sola la S-88 más reciente de los ancianos que trae asistencia; va después de personas y contactos (paso 2 o 3) o sola, sin marcar la semana como importada.
  - 217/217 comprobaciones (6 nuevas: años, formulario, mismo año, aplanada, base y revisión) y banco de sincronización 35/35 (nueva: la asistencia, de ida y vuelta). Capturas con una base nueva y datos inventados («K7»); escribir en la tabla, comprobado con la herramienta de capturas (acción «Escribir=»).
- 29/11/2026 · Publicada la v2.1.95.
- 29/11/2026 · Con permiso del usuario, metidas en la base real las S-88 de las carpetas de las visitas (1 - Congregaciones\Visita N): 49 con datos, 1.028 filas de 18 congregaciones (de 2021-09 a 2026-10), de la visita más antigua a la más reciente y sin que lo vacío borre (2 cifras distintas en Almendralejo y 2 en Mérida-Centro: gana la más reciente). Sin datos: 6 de Azuaga (un inventario) y el formulario en blanco de Castuera. Octubre de 2026 de Mérida-Centro viene a medias en su S-88 (1 reunión entre semana).
  - Primero el usuario abrió y cerró la app para que creara la tabla y sus disparadores (si no, las filas no se apuntan en SCCosmos_Cambios y no viajan). Una transacción que solo seguía con 3 disparadores, la tabla vacía y SCCosmos_Silencio vacía: 1.028 cambios apuntados para sincronizar y 18 líneas en el historial (una por congregación, con el nombre del equipo, como las de la app en este PC). Copia antes: copia_antes_de_importar_s88_20261129.
- 29/11/2026 · v2.1.96: subir la contabilidad de la congregación (S-30 y S-26). El usuario decidió: la resolución se queda en la tabla (cada S-30 la trae como desembolso del mes) y el saldo máximo se quita de todo (de la tabla, de la fila y de la lectura y el guardado; la columna SaldoMaximo de la base se queda sin usar, con lo que tenía, por los dispositivos con versiones anteriores). Columna nueva ContabilidadMes.Conciliacion (1 cuadra, 0 no, vacía sin dato), con su permiso, en AsegurarColumnasNuevas; la sincronización ya conserva las columnas que el otro dispositivo no conoce (ConservarColumnasAusentes).
  - ConvertidorCuentas (SincroCompartido), página a página. S-30: «Total recibido para la congregación» (la columna Gastos), mes y número de la congregación de la cabecera; de los desembolsos, la obra mundial, la resolución («Obra mundial (resolución)» o «Resolución de donaciones mensuales») y el mantenimiento (las líneas que lo mencionan: comité, cuenta o pago de mantenimiento); y «Fondos … disponibles al final del mes» (Saldo). S-26: cuadra si el punto 9 coincide con el total de fondos al final del mes o, si queda efectivo sin ingresar, con la cuenta bancaria que da la nota del formulario (el usuario aceptó marcar estas); punto 9 vacío o distinto, no cuadra; sin total ni nota, no se sabe y no se toca. También el diseño de «Asistente» (DynamicPDF: «(línea 9)», rótulos en dos líneas, referencias entre rótulo y cifra) y la fecha partida de las impresas en iPhone.
  - Probado con las 150 S-30 y 212 S-26 del PC (copias, solo recuentos; borradas). S-30: 126 leídas (recibido, obra mundial y saldo en todas; resolución en 121, las 5 de «Asistente» no la traen; mantenimiento en 62), el número de congregación de la cabecera igual al de su carpeta en las 126 y el mes igual al del nombre del archivo en las 22 que lo dicen. S-26: 164 conciliaciones, 119 cuadran con el total, 5 con la cuenta bancaria, 37 con el punto 9 vacío y 3 no cuadran. No se leen: 17 S-30 y 27 S-26 escaneadas, 9 archivos de 232-270 bytes que no son PDF, 7 «S-26» que son tarjetas S-21 y 12 sin rótulos legibles (Print to PDF, Word, Acrobat).
  - Visitas › Contabilidad: botón «Subir cuentas…» (varios archivos a la vez; abre la carpeta «Cuentas de la congregación» de los ancianos de esa visita) y columna «Conciliación» con un check que también se marca a mano (se guarda al pulsarlo); sin «Saldo máx.» ni el saldo en rojo que dependía de él (era solo color). Revisión (CuentasWindow): por mes y dato, lo que quedará y «antes: …», «sin cambios» o «nuevo»; la conciliación con su motivo; aparte, los archivos que no se pueden usar y por qué (escaneado, de otra congregación según la cabecera, otro diseño). Lo que no traen los archivos no borra nada.
  - 225/225 comprobaciones (8 nuevas) y banco de sincronización 36/36 (nueva: la conciliación viaja y vuelve al cambiar otro dato). Capturas con datos inventados; el check, pulsado con la herramienta de capturas (acción «Marcar=»).
- 29/11/2026 · Publicada la v2.1.96.
- 29/11/2026 · Con permiso del usuario (tras abrir y cerrar la app, que creó la columna Conciliacion), metidas en la base real las S-30 y S-26 de las carpetas de las visitas: 118 meses de 9 congregaciones (112 nuevos), de la visita más antigua a la más reciente; lo que trae la S-30 gana a lo escrito a mano (decisión del usuario) y lo que no trae no se toca.
  - De los 15 meses escritos a mano: 7 de Jerez ya coincidían con su S-30 (se dejan), 6 estaban a cero y se rellenaron (5 de Ciudad Jardín y 1 de Jerez) y 2 sin S-30 legible quedan igual (Ciudad Jardín 2026-06, Trujillo 2026-08). Conciliación: 67 cuadran, 37 no y 23 sin dato; en 4 meses dos S-26 decían distinto y ganó la más reciente.
  - Una transacción que solo seguía con los 3 disparadores, la columna nueva, la tabla con sus 15 filas y SCCosmos_Silencio vacía: 118 cambios apuntados para sincronizar (112 nuevos y 6 renovados) y 9 líneas en el historial. Copia antes: copia_antes_de_importar_cuentas_20261129.
- 29/11/2026 · v2.1.97: dos peticiones del usuario.
  - Formulario de los ancianos: una dirección tiene que tener calle (un municipio o una ciudad solos no valen). Ya se quitaban de la lista los pueblos solos («locality» en Google, «Geography» en TomTom, sin calle en OpenStreetMap); quedaban dos huecos: las sugerencias de Google sin tipos se daban por buenas, y un «sitio» de un pueblo sin calle. Ahora las de Google sin tipos no salen; al elegir una de Google se piden también addressComponents y types (la misma tarifa, Place Details Essentials, comprobado en la documentación) y, si no tiene calle (un componente «route», o ser dirección, calle, cruce o edificio), el PC contesta «{"sinCalle":true}» y la página avisa «⚠ Esa no tiene calle…» y no la da por buena; en TomTom, fuera también los sitios sin streetName. Script comprobado con node --check.
  - Visitas › Mapa: el salón del Reino ya salía, pero como otra chincheta (roja) que sin color no se distingue: ahora es un cuadrado «SR». Dos capas en el propio mapa, desactivadas al abrirlo: «Otras congregaciones: territorios y salones» (los polígonos de ElementosMapa de las demás, en naranja con borde discontinuo; sus salones, «SR» con borde discontinuo) y «Publicadores de otras congregaciones» (círculos; sin bajas ni trasladados; solo los ya geolocalizados, 350 de 1.897 en la base, porque se geolocalizan al abrir el mapa de cada congregación); leyenda de las formas. JavaScript sin sintaxis moderna (el control del mapa es el de Internet Explorer).
  - 226/226 comprobaciones (1 nueva: la elegida de Google tiene que tener calle; ajustadas las de sugerencias de Google y TomTom). Mapa comprobado con una base temporal con el esquema y datos inventados (tres congregaciones): su HTML, guardado con la herramienta de capturas (acción «GuardarMapa=»), visto en el navegador con las capas apagadas y encendidas.
- 29/11/2026 · Publicada la v2.1.97.
- 30/11/2026 · v2.1.98: el S-13 en PDF (lo pidió el usuario con el de Badajoz - Puente Real, visita 3).
  - Páginas con varios formularios uno debajo de otro (un PDF hecho juntando hojas): se leían como un registro por zonas en columnas y salían territorios basura («26 en que se Fecha en que…»); ahora cada formulario, desde su título «REGISTRO DE ASIGNACIÓN…», por separado.
  - Números por zonas con guion («4-1», «11-28»): no se reconocían (zonas enteras sin salir); y el número ya no se toma por la última fecha («4-20» no es abril de 2020).
  - Territorios sin ninguna asignación en el año: ahora salen, con su última fecha.
  - La zona salía dos veces («2 Bda. Llera Bda. Llera») al convertir una carpeta (Calendario): el PDF ya venía con el nombre compuesto y ConvertirCarpeta lo componía otra vez; ahora una vez. ConvertirArchivo sigue igual (el PDF compuesto, el Excel tal cual).
  - Formularios sin la zona escrita: se tomaba la cabecera de la tabla como zona («1 Asignado a Asignado a…»: 1.155 nombres en los S-13 del PC); ahora van sin zona. Partículas tras « - » en mayúscula («Las Moreras - La Cañada»).
  - El S-13 de Puente Real: de 40 territorios (6 basura) a 264, todos los del PDF (163 asignados, comprobados contra el PDF). Los 96 S-13 del PC, antes y después (copias, solo recuentos; borradas): ningún número perdido ni con menos asignados, 0 nombres basura (antes 1.155); los territorios repetidos por la zona basura se juntan (Azuaga, Trujillo, Mérida-Centro).
  - Pendiente del usuario: en la base, 157 territorios de Azuaga (97) y Mérida-Centro (60) con «Asignado a…» en el nombre, 48 de ellos repetidos con su nombre limpio (sin tocar); y Bda. Llera, tres hojas con el mismo título (1-9, 1-3, 1-16) que se juntan por número como hojas de continuación.
  - 229/229 comprobaciones (3 nuevas, con un PDF hecho en la prueba: dos formularios en una página, números con guion, sin asignar, un número que parece fecha y un formulario sin zona).
- 30/11/2026 · Publicada la v2.1.98.
- 30/11/2026 · Con permiso del usuario, limpiados en la base real los territorios con «Asignado a…» en el nombre (importados con el lector antiguo): Azuaga 74 renombrados y 23 repetidos juntados (de 132 a 109), Mérida-Centro 35 y 25 (de 205 a 180); los nombres, idénticos a los que da el lector nuevo con sus S-13 de la visita 3 (la próxima importación los reconoce y conserva fecha de creación y vínculos). Del repetido se queda el de nombre limpio, con la asignación más reciente (en los 48 era ya la suya), la última fecha más reciente y el vínculo con la persona. Una transacción con los 3 disparadores, los recuentos exportados y SCCosmos_Silencio vacía: 205 cambios para sincronizar y 2 líneas en el historial. Copia antes: copia_antes_de_limpiar_territorios_20261130. Bda. Llera (tres hojas con el mismo título) sigue pendiente del usuario.
- 30/11/2026 · v2.1.99: la asistencia (S-88) admite varios archivos a la vez, en «Importar actividad» (bloque 4: «Examinar» con selección múltiple y, de la carpeta de los ancianos, todas las que traen asistencia) y en Visitas › Reuniones › «Subir S-88…». La revisión (`AsistenciaWindow`, ahora con una lista de rutas) las junta con `Juntar`: de la más antigua a la más reciente por fecha de modificación; el mismo mes y reunión, lo de la más reciente, y lo que esa no trae, de la otra. Las que no sirven salen en una línea aparte con el motivo. Prueba nueva: Windows 230/230.
- 30/11/2026 · Publicada la v2.1.99.
- 30/11/2026 · v2.1.100: S-21 «Registro de publicador» con dos años de servicio en la página (`TarjetaAntigua` → `TarjetasAntiguas`, en `ConvertidorS21`). Antes se quedaba solo con la sección del año mayor (o, si estaba vacía, la de más datos); ahora esa va primero y cada otra sección con datos y con su año impreso es otra tarjeta. La importación ya guardaba la actividad de cada año de la misma persona (Windows, la revisión y Android). El resumen de la conversión dice personas y años (`PersonasYAnios`: «72 personas · años de servicio 2026 y 2027»). Puente Real (visita 3): de 72 a 144 tarjetas (2027 y 2026). Regresión con 3.921 PDF de las tres visitas, el lector del commit anterior contra el nuevo: ninguna tarjeta de antes cambia ni falta; 688 nuevas, todas del año anterior al de su página (603 de 2025, 72 de 2026 y 13 de 2015–2024). Pruebas nuevas: Windows 232/232.
- 30/11/2026 · Publicada la v2.1.100.
- 30/11/2026 · v2.1.101: datos de contacto en PDF con las celdas centradas en vertical (Puente Real, «Contactos_reconstruidos»): en una fila de varias líneas, arriba y abajo va lo que ocupa dos y en medio lo de una, y el lector suponía el nombre en la primera, así que el resto de un nombre largo salía como otra persona y el principio de cada dirección se pegaba a la persona de antes. En `ConvertidorContactos.Pdf`: `Entrelazadas` (dos líneas a menos de 0,9 altos de letra que no comparten columna) y `AnadirFilas` por bandas (cada columna de arriba abajo; luego la regla de siempre); la cabecera también con sus líneas entrelazadas («Teléfono de contacto») y para `Cortes`; `EsPieConTexto` quita la última línea muy apartada que acaba en el número de página (cruzaba las columnas y descolocaba los cortes); `QuitarTitulosDePagina`, la primera línea muy apartada que se repite (salvo números) en otras páginas; `Unir` junta sin espacio un email partido al final de la línea. Puente Real: de 96 filas y 82 «personas» (con trozos y datos cruzados) a 72 personas (como sus S-21), 69 con datos, con dirección, los dos teléfonos y el de contacto. Regresión con 4.173 PDF de las visitas (lector del commit anterior contra el nuevo): 79 listas iguales; mejoran Puente Real (visitas 1 y 3: emails partidos y filas), Jarandilla (visitas 1 y 2: de 46 a 74 personas con dirección y emergencia) y Don Benito (visitas 1 y 2: los 77 nombres partidos, enteros, y su contacto de emergencia); los demás cambios, en documentos que no son listas (S-13, informes). Prueba nueva: Windows 233/233.
- 30/11/2026 · Publicada la v2.1.101.
- 30/11/2026 · v2.1.102, formulario de los ancianos: (1) los archivos subidos, con su nombre como enlace para descargarlos (el servidor sirve el GET sin firma con el código del enlace, el mismo permiso que para subir o quitar, y con `Content-Disposition`; la descarga firmada para otro PC no cambia); (2) cada asunto con «Lo propone» (los ancianos de `acompanantes` y «El cuerpo de ancianos»; sin ancianos, se escribe), obligatorio si hay asunto: se envía `{texto, propone}` y `ProgramaWeb.AEventos` lee ese formato y el antiguo (solo texto) y da «Asunto (lo propone X)» para la agenda; (3, 4 y 6) «Las llevaré en físico» / «Los llevaré en físico» en las cuentas de la congregación, en las del Comité de Mantenimiento y en los territorios variados (con la casilla marcada no es obligatorio subirlas; se envía `fisico` y Visitas lo muestra en «Archivos de los ancianos» con `ProgramaWeb.TextoEnFisico`); (4 y 5) dos casillas nuevas en los datos de la congregación (Circuito, Windows y Android): «Congregación de contacto» (`Congregaciones.CongregacionContacto`) y «Congregación coordinadora de idioma» (`CoordinadoraIdioma`), INTEGER DEFAULT 0 con `AsegurarColumnasNuevas` (se sincronizan; los disparadores solo apuntan la clave): las cuentas de mantenimiento solo salen, y obligatorias, en la de contacto; la S-28, en la coordinadora; (7) en exhibidores, la explicación del S-61 con la cita en cursiva. Comprobado en el navegador con un servidor de prueba (datos inventados): lo que sale según las casillas, enlaces, casillas guardadas y recuperadas, y los errores al enviar. Pruebas: Windows 237/237 (asuntos con quién y el formato antiguo, «Llevarán en físico», las dos casillas en el formulario, descarga sin firma con su nombre).
- 30/11/2026 · Publicada la v2.1.102 (banco de sincronización 36/36).
- 30/11/2026 · v2.1.103: al subir los datos de contacto (`ContactosWindow`), de cada persona se elige qué datos se guardan: cada dato que cambia (teléfono, email, dirección, contacto de emergencia) lleva su casilla, marcada por defecto; desmarcado, sale tachado y no se guarda (lo demás de esa persona, sí). `DatoContacto` con `Guardar`/`SeGuarda` (lo elegido se conserva en la fila al elegir otra persona); la fila cuenta para guardar con `HayElegidos`; marcar un dato marca la fila y desmarcarlos todos la desmarca. Las casillas de arriba (todo un campo para toda la lista) siguen igual. Columnas: «En la lista» 1,5* y «Teléfono» 1,6*, para que quepa la casilla. Prueba nueva: Windows 238/238.
- 30/11/2026 · Publicada la v2.1.103.
- 01/12/2026 · v2.1.104, textos del formulario de los ancianos: «Datos de contacto de todos los publicadores (incluidos los inactivos)»; bajo la S-21, «Del año de servicio actual y el anterior. Súbelas por grupos de predicación.»; bajo la S-88, «Del año de servicio actual y el anterior.». La explicación bajo el título, con una función común (`explicacion`: un texto o [antes, en cursiva, después], como la del S-61 en exhibidores), también en el bloque de la S-21 (el de los grupos). Comprobado en el navegador con el servidor de prueba (datos inventados).
- 01/12/2026 · Publicada la v2.1.104.
- 01/12/2026 · v2.1.105, datos de contacto frente a JW Hub (opción 1 aprobada por el usuario): tras subir las listas de contacto, el teléfono, el email y la dirección de SCCosmos difieren a propósito de los de JW Hub y la sincronización nocturna del móvil avisaba cada noche. Ahora, de esos tres, solo se avisa si JW Hub cambia (o si en SCCosmos están vacíos). `ContactoJwHub` (compartido): `Avisar` (sin nada en JW o igual, no; sin nada aquí, sí; distinto, solo si JW cambió desde lo anotado; la primera vez, no, y se anota), `Anotacion`, `Leer` y `Anotar` (UPSERT que solo escribe si cambia algo). Lo anotado va en una tabla nueva, `JwHubUltimo` (PersonaId, Telefono, Email, Direccion, Fecha), creada en `AsegurarColumnasNuevas` y sincronizada como las demás (clave primaria); no en la ficha, porque la sincronización resuelve por fila y una anotación nocturna en el móvil podría pisar un cambio del PC aún no recibido. Un dispositivo con la versión anterior se salta la tabla («La tabla no existe en esta base»). Se anota lo que no avisa al analizar y lo que avisa al resolverlo o descartarlo (así un cambio real de JW no se pierde si no se revisa ese día). Aplicado en el móvil (análisis nocturno, revisión: descartar anota y lo explica; resolución: no propone esos datos si no avisan, con «JW Hub» marcado por defecto pisaban lo importado, y anota al guardar) y en el PC (`SyncHubWindow.HayConflicto`, anotación al analizar, al resolver y al descartar; `FormularioPersonaWindow` desde JW Hub, igual; `SincronizadorJWHub.DetectarConflictoSincronizador`, que forzaba hasta tres relecturas por persona). Pruebas nuevas: Windows 241/241 (la regla, la anotación y la revisión del PC con una ficha inventada); Android compila.
- 01/12/2026 · Publicada la v2.1.105 (banco de sincronización 36/36). Instalada en el PC con una compilación de desarrollo de `bin` abierta (no se tocó).
- 01/12/2026 · v2.1.106, mapa de Visitas (`DibujarMapa`): la misma chincheta (SVG) para todos los publicadores, azul los de esta congregación y del color de la suya los demás; los salones, una casita (la de esta, mayor); los territorios de las demás, cada congregación con su color (paleta para daltonismo, sin azules) y su trazo (continuo, discontinuo, de puntos), asociados por el nombre como los de esta (el igual o el nombre más largo contenido), los que no encajan en gris punteado («Sin congregación»); al pasar el ratón, el nombre de la congregación, y al activar sus capas, una leyenda con cada una. Cada publicador lleva «Editar» en su globo: `PuenteMapa` (ComVisible, `ObjectForScripting`) abre su ficha con `AbrirFormularioPersona` y, si se guarda, el mapa se vuelve a dibujar. JavaScript ES5 (el control es el de IE). Comprobado con el HTML que guarda la herramienta de capturas (`GuardarMapa=`) y datos inventados. Pendiente de respuesta: normalizar direcciones y usar Google (coordenadas y mapa).
- 01/12/2026 · Publicada la v2.1.106.
- 01/12/2026 · v2.1.107, direcciones de las personas (el usuario eligió: Google para las coordenadas, la corrección propuesta para confirmar y el callejero de Google cuando haya clave). `DireccionesPersonas` (compartido): `Limpiar` (sin internet: la vía entera al principio, «C/», «Avda.», «Pza.», «Bda.»…; las abreviaturas sin punto, solo si no sigue una letra, «Callejón» y «Rdaxxx» no se tocan; sin «nº»; espacios y comas; mayúscula inicial solo si venía toda en mayúsculas o minúsculas, con «de», «la»… en minúscula y «A» de puerta en mayúscula); `SituarAsync` (Google Geocoding → TomTom → OpenStreetMap; de Google y TomTom solo vale la calle, de OpenStreetMap lo que encuentre, como hasta ahora; sin conexión devuelve «no contestó» y el mapa se para en vez de marcar 999; una clave rechazada o sin cupo no se vuelve a probar en 10 minutos; OpenStreetMap, una petición por segundo); `CorregirAsync` (la de Google, compuesta con la calle, el número, el piso y la puerta de la original, el código postal y el municipio; no se propone si Google la encuentra a medias, si el número no coincide, si se perdería un nombre de la original —con una o dos letras de margen para las erratas— o si tras el número hay algo que no es piso, puerta, código postal ni municipio; si no, la limpia); `CallejeroGoogleAsync` (Map Tiles API: sesión reutilizada hasta que caduca; sin clave o sin la API activada, OpenStreetMap). Aplicado en el mapa de Visitas y el de Personas (coordenadas y callejero; fuera la espera fija de 1,5 s), en la ficha (botón «Corregir» que enseña ahora/corregida y solo cambia si se acepta, y vuelve a buscar las coordenadas al guardar salvo las fijadas a mano; al guardar sin coordenadas, la misma cadena) y en la importación de contactos (bajo cada dirección que se va a guardar, «Corregida: …» con su casilla desmarcada; Google solo para esas filas, de una en una y una vez por dirección; botón «Usar las N direcciones corregidas»). El buscador mientras se escribe en la ficha sigue con OpenStreetMap. Pruebas nuevas con respuestas inventadas (sin red): Windows 258/258; banco 36/36. Pendiente: que el usuario active Geocoding API y Map Tiles API en su clave. Ojo: las condiciones de Google permiten guardar sus coordenadas 30 días y piden verlas sobre su mapa (con el callejero de Google se cumple lo segundo).
- 01/12/2026 · Publicada la v2.1.107 e instalada en el PC.
- 01/12/2026 · v2.1.108, «Dirección (línea 2)» (pedido por el usuario: el piso, la escalera…, opcional, que no cuente para las coordenadas ni se busque en Google). Columna nueva `Personas.Direccion2` (TEXT, en `AsegurarColumnasNuevas`), que guarda el registro raíz como el contacto de emergencia (`ObtenerDireccion2Persona`/`GuardarDireccion2Persona` en el PC; `CamposExtraPersonaMobile.Direccion2`/`GuardarDireccion2PersonaMobile` en el móvil); en un traslado se copia solo si la dirección no cambia. Campo en la ficha del PC (bajo la dirección) y en la del móvil (bajo la dirección; «Ver en mapa» y «Localizar» siguen con la dirección sola). Formulario de los ancianos: «Dirección (línea 2)» opcional, texto libre, en cada comida, en el alojamiento y en cada visita de pastoreo (`direccion2` en lo enviado; se rellena con lo enviado antes; lo enviado con versiones anteriores, sin él, se lee igual); en la agenda va en las notas del evento, no en la ubicación (que es la que usan el mapa y los trayectos). Comprobado en el navegador con un servidor local y datos inventados, y la ficha con la herramienta de capturas. Pruebas: Windows 260/260. Un móvil sin actualizar conserva la columna (no la conoce) y no la enseña.
- 01/12/2026 · Publicada la v2.1.108 e instalada en el PC.
- 01/12/2026 · v2.1.109, cupo gratis de Google. Explicadas al usuario las condiciones (versión EEA: las coordenadas de la Geocoding API, 30 días; la dirección de Google, no junto a un mapa salvo confirmada por el usuario); decidió guardar las coordenadas de Google y usar su callejero, sin pasar de lo gratis. `CupoGoogle` (compartido): apunta lo gastado por día y por mes (los de Google: hora del Pacífico, UTC−8) en `cupo_google.json` junto a la base (lo pone `InicializarDatabase`; no se sincroniza; se relee en cada apunte por si hay otra copia de la app abierta) y se para antes: Geocoding 300/día y 9.000/mes (gratis: 10.000), teselas 3.000/día y 90.000/mes (gratis: 100.000). `GoogleAsync` no pregunta sin cupo (siguen TomTom y OpenStreetMap); `CallejeroGoogleAsync` no da sesión sin cupo y apunta la creación de la sesión. `CallejeroMapa` (PC): el JavaScript del callejero de los dos mapas, con una capa de Google cuyo `getTileUrl` apunta cada tesela antes de pedirla (`window.external.Tesela()`: `PuenteMapa` en Visitas, `PuenteCallejero` en Personas) y, sin cupo o sin poder apuntarla, pasa a OpenStreetMap («sin cupo de Google por hoy»). Comprobado en un WebBrowser de verdad (herramienta de capturas, `Callejero:puerto`) con un Google falso local y el cupo a 10 del límite: apuntadas 10, recibidas 10, y el mapa pasó a OpenStreetMap. Pruebas: Windows 267/267.

### v2.1.3 — 31/10/2026 (Windows; antes = 2.1.2 instalada, dos rondas alternas)

| Medida | Antes | Después |
|---|---|---|
| Cierre de la ventana (incluye el vaciado) | 737–755 ms | 568–588 ms |
| CPU en reposo (60 s) | 1,07–1,15 % | 1,30–1,33 % (sin explicar; a analizar) |
| Error provocado (`SCCOSMOS_PRUEBA_ERROR=1`) | la app se cerraba | anotado con su pila en `errores.log` y la app sigue |

Móvil (v2.1.3, 31/10/2026): salir a segundo plano 0 ms (sin bloqueo); envío en segundo plano 3.576–3.934 ms (antes 4.031–4.403); arranque de la sincro 1.820 ms (antes ~3.300); sin errores anotados; el PC conecta con el móvil (192.168.1.39:47311). v2.1.3 instalada en el móvil y en el PC.

### v2.1.4 — atasco de la carpeta y cierre de Windows (31/10 y 01/11/2026)

| Medida | Antes | Después |
|---|---|---|
| PC: posición publicada en la carpeta / contador | 16.192 / 55.097 (retrocedía al compactar) | 55.097 / 55.097 a los 40 s |
| Móvil: envío al salir (segundo plano) | 3.576-3.934 ms | 5 ms (3 de 3) |
| Reposo 60 s con PC y móvil abiertos: líneas nuevas en la carpeta | PC +6 en 40 s (respondiendo al bucle del móvil) | PC 0; móvil 2 confirmaciones |
| Cierre de Windows sin nada pendiente | aviso de error y la ventana no se cerraba | 61-73 ms |
| Errores anotados en el móvil | 0 | 0 |

### v2.1.5 — S16 (01/11/2026, PC con el móvil abierto)

| Prueba | Resultado |
|---|---|
| Primera vez con S16 | huellas de referencia de los 3 dispositivos; sin releer (archivo del PC 26 líneas, contador 55.133, sin cambios) |
| Huella del móvil alterada a propósito | relee una vez: +12 confirmaciones (26 → 38 líneas), contador 55.133 sin cambios, huella restaurada (707126BC···) |
| 30 s después | 38 líneas: sin bucle |
| Errores (PC y móvil) | ninguno |

### v2.1.6 — S17 (01/11/2026)

| Medida | Antes | Después |
|---|---|---|
| PC: lecturas de la carpeta en reposo | 1 cada 6 s (1.277 KB, 6,4 MB de memoria temporal, 12 ms) | 1 al arrancar + 1 de seguridad cada 2 min |
| PC: recolecciones completas de memoria | 1 por pasada (13 en 72 s) | 3 en 2 min |
| PC: CPU en reposo (60 s) | 688 ms (1,15 %) | 391 ms (0,65 %) |
| Emulador Android (x86_64, SAF): cada pasada | 2.904 KB leídos, 151-278 ms | 0 lecturas si nada cambia |
| Cambio en un archivo | — | se lee solo ese archivo en la pasada siguiente (PC y emulador) |

### v2.1.7 — S6, actividad de personas (01/11/2026; copias de la base real, persona con 24 meses)

| Caso | Antes (cambios a sincronizar) | Ahora | Resultado final |
|---|---|---|---|
| Guardar la ficha sin cambios | 48 (24 borrados + 24 altas) | 0 | igual, `Id` conservados |
| Cambiar las horas de un mes | 48 | 1 | igual |
| Quitar un mes / añadir uno | 47 | 1 | igual |
| Un mes guardado con mayúscula | 48 | 2 | igual |
| Mes repetido en la lista | error, sin cambios | error, sin cambios | igual |
| Vaciar la actividad / volver a ponerla | 24 / 24 | 24 / 24 | igual |
| Otras 2 personas, guardar sin cambios | 48 | 0 | igual, `Id` conservados |

### v2.1.8 — S6, instantánea mensual de Personas (01/11/2026; copias de la base real)

| Caso | Antes (cambios a sincronizar) | Ahora | Resultado final |
|---|---|---|---|
| Guardar desde Visitas (instantánea existente) | 2 (borrado + alta) | 1 (actualización, mismo Id) | igual |
| Instantáneas duplicadas del mes | 3 | 2 | igual (queda 1) |
| Mes sin instantánea | 1 alta | 1 alta | igual |
| Actividad colgada de la instantánea | 2 + 1 | 1 + 1 | igual |
| Ficha raíz borrada | 1 borrado | 1 borrado | igual |
| Tablas `Personas` y `ActividadPersonas` completas | — | — | iguales |

### v2.1.9 — S6, importación de territorios en Windows (01/11/2026; congregación de 970 registros, copias de la base real)

| Caso | Antes (cambios a sincronizar) | Ahora | Resultado final |
|---|---|---|---|
| Reimportar la misma lista (1.ª vez; se vacían 397 vínculos) | 1.940 | 397 | igual y en el mismo orden |
| Reimportar la misma lista otra vez | 1.940 | 0 | igual |
| Cambiar un dato | 1.940 | 1 | igual |
| Registro nuevo a mitad de lista / al final | 1.941 | 486 / 1 | igual |
| Quitar un registro de en medio | 1.941 | 648 | igual |
| Lista vacía / volver a la original | 971 / 970 | 971 / 970 | igual |

### v2.1.10 — S6, programa de la visita en Windows (01/11/2026; mes de 28 actividades, copias de la base real)

| Caso | Antes (cambios a sincronizar) | Ahora | Resultado final |
|---|---|---|---|
| PDF: reimportar el mismo programa | 56 | 0 (la 1.ª vez, 10) | igual y en el mismo orden |
| PDF: cambiar una hora | 56 | 1 | igual |
| PDF: actividad nueva a mitad / 3 menos | 57 / 55 | 15 / 3 | igual |
| Importar reemplazando, mismas actividades | 56 | 0 (la 1.ª vez, 22) | igual |
| Importar añadiendo | 26 | 26 | igual |
| PDF con lista nula (error) | borraba el mes | el mes queda intacto | diferencia a propósito |

### v2.1.11 — S6, asambleas en Windows (01/11/2026; copias de la base real)

| Caso | Antes (cambios a sincronizar) | Ahora | Resultado final |
|---|---|---|---|
| Asamblea sin cambios (19 partes + 28 del organigrama) | 94 | 0 | igual y en el mismo orden |
| Cambiar una parte / 2 menos en el organigrama | 94 | 1 / 2 | igual |
| Parte nueva a mitad | 95 | 11 | igual |
| Reunión de precursores sin cambios (13 partes) | 28 | 0 | igual |
| Cambiar o añadir una parte / sesión nueva con una parte | 28—29 / 32 | 1 / 2 | igual |
| (Aparte, en los dos: la cabecera y las semanas del calendario) | 1—3 | 1—3 | igual |

### v2.1.12 — Bloque 4, errores del motor de sincronización (01/11/2026)

| Prueba | Resultado |
|---|---|
| PC, 60 s con la sincronización activa | 0 errores ocultos anotados |
| Emulador, 40 s con la carpeta de prueba | 0 errores, sin caídas |
| Filtro de `SincroDiagnostico` (12 casos) | anota lo inesperado, ignora cortes de red y cancelaciones, 1 apunte cada 10 min por sitio, no falla aunque falle el registro |

### v2.1.13 — Bloque 4, guardados de Windows y sincronización de Android (01/11/2026)

| Prueba | Resultado |
|---|---|
| PC, 30 s (incluye los parches de datos al arrancar) | 0 errores ocultos anotados |
| Emulador, 25 s (inicio de la sincronización y canal por carpeta) | 0 errores, sin caídas |

### v2.1.14 — S21, fusión de duplicados (01/11/2026; copias de la base real, persona con 24 meses)

| Caso | Antes | Ahora |
|---|---|---|
| Sin meses repetidos (3 propios) | pasan 3 | pasan 3 |
| 2 repetidos + 2 propios | pasan 0 y se pierden los 2 propios (error oculto UNIQUE) | pasan los 2 propios |
| Todos repetidos | pasan 0 (error oculto) | pasan 0, sin error |
| Repetido con otra mayúscula + 1 propio | pasan 2 (mes duplicado) | pasa 1 |
| Sin actividad | 0 | 0 |

### v2.1.15 — Bloque 5, ReadyToRun en Windows (01/11/2026; recorrido de medición, medianas de 3 rondas alternas)

| Medida | Antes (JIT) | Después (ReadyToRun) |
|---|---|---|
| Arranque hasta la ventana | 177 ms | 156 ms |
| Bloqueo del arranque (Inicio) | 545—555 ms | 491—519 ms |
| Bloqueos de la interfaz (suma) | 1.698 ms | 1.396 ms |
| Primera / segunda apertura de páginas (suma) | 2.633 / 2.461 ms | 2.564 / 2.296 ms |
| ZIP de la versión | 87,1 MB | 60,5 MB |

### v2.1.16 — S13b, Calendario (01/11/2026; recorrido de medición, ReadyToRun, 2 rondas)

| Medida | Antes | Después |
|---|---|---|
| Bloqueo de la interfaz al dibujar la tabla | 204—247 ms (cada vez) | ninguno por encima de 200 ms |
| Segunda navegación al Calendario | 488—516 ms | 316—322 ms |
| Relleno de datos | 24—49 ms | 25—48 ms |
| Posición al abrir (semana actual) | 58,6 % | 58,3 % (misma vista) |

### v2.1.17 — S22, parches de datos (01/11/2026; banco de consola sobre copias de la BD, texto exacto de las dos versiones)

| Medida | Antes | Después |
|---|---|---|
| Coste por llamada sin nada que corregir (abrir conexión + parches; 300 llamadas x 3 rondas) | 6,24—6,51 ms | 3,22—3,26 ms |
| Con otra conexión escribiendo (espera de 1 s por sentencia) | 3.274—3.291 ms y 3 errores | 4 ms y ninguno |
| Comprobación previa (limpia, origen, nombre, duplicado, inocuo) | — | 5 de 5 aciertos |
| Resultado con datos que corregir (Personas y recomendaciones) | referencia | 0 filas distintas |

### Bloque 7 — banco `SincroPruebas` (02/11/2026)

| Ejecución | Resultado | Duración |
|---|---|---|
| Tal cual estaba (16/10) | no compila (46 errores) | — |
| Revivido, sin dar por sincronizados A/B/C | 5/11 | 151 s |
| Revivido | 11/11 | 42 s |
| Con las pruebas 12 y 13 (dos rondas) | 13/13 y 13/13 | 113 y 112 s |
| Sin la huella de S16 (a propósito, revertido) | 12/13: falla la 12 | 160 s |

### Bloque 7 — comprobación antes de publicar (02/11/2026; con una copia recortada del script, sin publicar nada)

| Caso | Resultado |
|---|---|
| Primera vez, sin marca | ejecuta el banco: 13/13, 119 s |
| Sin cambios | se salta, 0 s |
| S16 desactivado a propósito | 12/13: no publica (código 1) y la marca no se mueve |
| Código restaurado | se salta y continúa |
| `-SinPruebas` | avisa y continúa |

### v2.1.18 — S23, puesta al día de un dispositivo nuevo por red (02/11/2026; banco, prueba 15, en el PC)

| Medida | Antes | Después |
|---|---|---|
| Recibir el registro entero (23.167 cambios) | 117 s | 16—17 s |
| Filas distintas entre A y el dispositivo nuevo al terminar | 0 | 0 |

### v2.1.19 — S2b, tarjeta de persona en Android (02/11/2026; Galaxy Z Fold7, pantalla exterior, Release arm64; 6 rondas por versión alternando, desde arranque en frío; 8 desplazamientos rápidos por pasada)

| Medida (mediana) | v2.1.18 | v2.1.19 |
|---|---|---|
| Primera pasada, creando tarjetas: p90 / p99 | 14,5 / 75 ms | 13,5 / 57 ms |
| Primera pasada: tirones | 6,2 % | 8,2 % (ruido: oscila entre 4 y 16 %) |
| Segunda pasada, ya creadas: p90 / p99 | 13,5 / 59 ms | 12 / 43 ms |
| Segunda pasada: tirones | 7,6 % | 2,6 % |
| Nodos en pantalla | 490 | 364 |
| Píxeles distintos (de 2.570.400) | — | 0 |

### v2.1.20 — S25, arranque en frío de Android (02/11/2026; Galaxy Z Fold7)

| Medida | v2.1.19 | v2.1.20 |
|---|---|---|
| `Arranque.SyncDiferido` | 2.346 ms (mediana de 51 arranques) | 210—247 ms |
| Lectura de copias de conflicto por arranque | 114 MB | 0 |
| Copias de seguridad de 32 MB por arranque | 2 | 0 |

### Incidente del arnés de pruebas (02 y 03/11/2026)

**Qué pasó.** Para probar la ficha real de Windows sobre una copia de la base, un arnés hizo `new App()` y bombeó el dispatcher. WPF arranca la aplicación en ese momento: abrió `MainWindow` y `SincronizacionRed.Iniciar()` puso en marcha el motor sobre la copia, con la identidad del PC. Dos ejecuciones publicaron a la carpeta real y por red al móvil: 7 personas y 14 meses inventados, `UltimaDescargaMartes` con la fecha de hoy y 2.246 filas de actividad con `Cursos` de vacío a `0` (sin efecto visible). El móvil los reenvió a su archivo. La base real del PC no llegó a tocarse. Se detectó por una entrada ajena en `errores.log`: la comprobación de «base real sin tocar» no bastaba.

**Reparación.** Antes de abrir la app en el PC, y ensayada sobre copias en los tres papeles (PC, móvil, móvil sin conectar): en el registro real, reenvíos de las 2.246 filas y de la configuración, y 27 borrados, con momento posterior a todo lo publicado y un `Seq` por encima de lo que el móvil había visto; `sqlite_sequence` adelantado para no reutilizar los Id. Publicado sin recortar por la ventana y leído el archivo del móvil antes de que se compactara. El ensayo encontró un fallo: la compactación se llevaba lo más antiguo, así que los borrados tienen que ir con el `Seq` más alto.

**Resultado.** Móvil y PC idénticos: 16.309 filas en todas las tablas, 0 diferencias; 0 filas de prueba; ningún cambio real perdido.

**Para que no se repita.** `SincronizacionRed.Iniciar()` no arranca si `DatabaseHelper.RutaParaPruebas` está puesta; el arnés usa `Application` sin `StartupUri` y aborta si existe `MainWindow` o el motor; tras una prueba se comprueba también la carpeta compartida; las compilaciones temporales con datos inventados llevan el motor desactivado y el emulador en modo avión.

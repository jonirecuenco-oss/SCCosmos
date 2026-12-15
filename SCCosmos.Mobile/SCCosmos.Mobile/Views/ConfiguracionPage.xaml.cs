using SCCosmos.Mobile.Services;
using Microsoft.Maui.Storage;
using Microsoft.Maui.ApplicationModel;
using SCCosmos.Mobile.Data;
using System.ComponentModel;

#if ANDROID
using SCCosmos.Mobile.Platforms.Android;
#endif

namespace SCCosmos.Mobile.Views;

public partial class ConfiguracionPage : ContentPage
{
    private bool _cargandoConfiguracionJwHub;

    public ConfiguracionPage()
    {
        InitializeComponent();
        HookAutoguardado();
        CargarConfiguracionJwHub();
        CargarDatosGlobales();
        CargarPerfil();
        PintarCoche();

        // Claves opcionales para los tiempos de viaje (TomTom/Google).
        TxtTomTomKey.Text =
            TiempoViajeService.ObtenerClaveTomTom();

        TxtGmapsKey.Text =
            TiempoViajeService.ObtenerClaveGoogleDeEsteMovil();

        ActualizarMensajeClavesViaje();


        // Selector nuevo entre dispositivos.
        CargarSincronizacion();

        // Versión y actualizaciones.
        CargarActualizaciones();

        // La sincronización entre dispositivos también la ajusta la
        // esposa: su móvil necesita sus propias direcciones y clave.
    }


    // =========================================================
    // VERSIÓN Y ACTUALIZACIONES
    // =========================================================

    private bool _cargandoActualizaciones;

    private void CargarActualizaciones()
    {
        _cargandoActualizaciones =
            true;

        LblVersionApp.Text =
            "Versión instalada: "
            + ActualizacionMobileService.VersionInstalada;

        SwitchActualizarAuto.IsToggled =
            ActualizacionMobileService.AutoActiva;

        _cargandoActualizaciones =
            false;
    }


    private void SwitchActualizarAuto_Toggled(
        object sender,
        ToggledEventArgs e)
    {
        if (_cargandoActualizaciones)
        {
            return;
        }

        ActualizacionMobileService.AutoActiva =
            e.Value;

        LblEstadoActualizacion.Text =
            e.Value
                ? "Se actualizará sola cuando haya una versión nueva."
                : "Se te avisará cuando haya una versión nueva.";
    }


    // Prueba del coche por el OBDLink (combustible y kilómetros).
    private async void BtnProbarCoche_Clicked(object? sender, EventArgs e)
    {
        await Navigation.PushAsync(new PruebaCochePage());
    }

    // ---- Coche (OBDLink): el Bluetooth del coche, los km puestos y la última lectura ----

    private void PintarCoche()
    {
        try
        {
            string nombre = CocheAndroid.NombreCoche;

            BtnBluetoothCoche.Text = nombre.Length > 0
                ? "Bluetooth del coche: " + nombre
                : "Elegir el Bluetooth del coche";

            if (SCCosmos.Sincro.Coche.Ultima(clave => DatabaseHelper.ObtenerConfiguracion(clave, "")) is not { } lectura)
            {
                LblCoche.Text = nombre.Length > 0 ? "Todavía no hay ninguna lectura del coche." : "";
                return;
            }

            var (datos, cuando) = SCCosmos.Sincro.Coche.Texto(
                lectura,
                DateTime.Now,
                DatabaseHelper.ObtenerConfiguracion("NombreSC", ""),
                DatabaseHelper.ObtenerConfiguracion("NombreEsposaSC", ""),
                SCCosmos.Sincro.AjustesAvisos.Leer(clave => DatabaseHelper.ObtenerConfiguracion(clave, "")).CombustibleMinimo);

            LblCoche.Text = datos + "\n" + cuando;
        }
        catch (Exception ex)
        {
            RegistroErrores.Anotar(ex, "Configuracion.Coche");
        }
    }

    private async void BtnBluetoothCoche_Clicked(object? sender, EventArgs e)
    {
        try
        {
            if (await Permissions.RequestAsync<PermisoBluetoothObd>() != PermissionStatus.Granted)
            {
                LblCoche.Text = "Sin el permiso de «Dispositivos cercanos» no se puede leer el coche.";
                return;
            }

            var emparejados = CocheAndroid.Emparejados();

            if (emparejados.Count == 0)
            {
                LblCoche.Text = "No hay dispositivos Bluetooth emparejados (¿está encendido el Bluetooth?).";
                return;
            }

            const string ninguno = "Ninguno (no leer el coche solo)";

            string? elegido = await DisplayActionSheetAsync(
                "Bluetooth del coche (la radio o el manos libres)",
                "Cancelar",
                null,
                new[] { ninguno }.Concat(emparejados.Select(d => d.Nombre)).ToArray());

            if (elegido is null || elegido == "Cancelar")
            {
                return;
            }

            if (elegido == ninguno)
            {
                CocheAndroid.ElegirCoche("", "");
            }
            else
            {
                var coche = emparejados.First(d => d.Nombre == elegido);
                CocheAndroid.ElegirCoche(coche.Direccion, coche.Nombre);
            }

            PintarCoche();
        }
        catch (Exception ex)
        {
            RegistroErrores.Anotar(ex, "Configuracion.BluetoothCoche");
        }
    }

    private void BtnGuardarKmCoche_Clicked(object? sender, EventArgs e)
    {
        // Sin puntos ni espacios: «187.512» vale igual que «187512».
        string cifras = new((TxtKmCoche.Text ?? "").Where(char.IsDigit).ToArray());

        if (!long.TryParse(cifras, out long km) || km <= 0 || km > 2_000_000)
        {
            LblCoche.Text = "Pon los km tal como los marca el cuentakilómetros.";
            return;
        }

        DatabaseHelper.GuardarConfiguracion(
            SCCosmos.Sincro.Coche.ClaveKmPuestos,
            SCCosmos.Sincro.Coche.Json(new SCCosmos.Sincro.Coche.KmPuestos(km, DateTime.Now)));

        TxtKmCoche.Text = "";
        TxtKmCoche.Unfocus();

        LblCoche.Text = $"Guardados: {SCCosmos.Sincro.Coche.Km(km)}. Valen desde la siguiente lectura del coche.";
    }

    private async void BtnLeerCoche_Clicked(object? sender, EventArgs e)
    {
        BtnLeerCoche.IsEnabled = false;

        try
        {
            if (await Permissions.RequestAsync<PermisoBluetoothObd>() != PermissionStatus.Granted)
            {
                LblCoche.Text = "Sin el permiso de «Dispositivos cercanos» no se puede leer el coche.";
                return;
            }

            LblCoche.Text = "Leyendo el coche…";

            string error = await Task.Run(CocheAndroid.LeerUnaVez);

            PintarCoche();

            if (error.Length > 0)
            {
                LblCoche.Text = error;
            }
        }
        catch (Exception ex)
        {
            RegistroErrores.Anotar(ex, "Configuracion.LeerCoche");
            LblCoche.Text = "No se ha podido leer el coche: " + ex.Message;
        }
        finally
        {
            BtnLeerCoche.IsEnabled = true;
        }
    }

    private async void BtnBuscarActualizacion_Clicked(
        object sender,
        EventArgs e)
    {
        BtnBuscarActualizacion.IsEnabled =
            false;

        LblEstadoActualizacion.Text =
            "Buscando…";

        try
        {
            var resultado =
                await ActualizacionMobileService
                    .ComprobarAsync();

            if (!resultado.Correcto)
            {
                LblEstadoActualizacion.Text =
                    "No se pudo comprobar: "
                    + resultado.Error;

                return;
            }

            if (resultado.Version == null)
            {
                LblEstadoActualizacion.Text =
                    "Todavía no hay ninguna versión publicada.";

                return;
            }

            if (!ActualizacionMobileService.HayNueva(
                    resultado))
            {
                LblEstadoActualizacion.Text =
                    "Estás al día (v"
                    + ActualizacionMobileService.VersionInstalada
                    + ").";

                return;
            }

            var version =
                resultado.Version;

            bool actualizar =
                await DisplayAlert(
                    "Actualización disponible",
                    "Hay una versión nueva de SCCosmos (v"
                    + version.Numero + ").\n\n"
                    + RecortarNotas(version.Notas)
                    + "¿Descargarla e instalarla ahora?",
                    "Actualizar",
                    "Más tarde");

            if (!actualizar)
            {
                LblEstadoActualizacion.Text =
                    "Actualización aplazada (v"
                    + version.Numero + ").";

                return;
            }

            await DescargarEInstalarAsync(
                version);
        }
        catch (Exception ex)
        {
            LblEstadoActualizacion.Text =
                "No se pudo comprobar: " + ex.Message;
        }
        finally
        {
            BtnBuscarActualizacion.IsEnabled =
                true;
        }
    }


    /// <summary>
    /// Descarga el APK y abre el instalador del sistema.
    /// </summary>
    private async Task DescargarEInstalarAsync(
        SCCosmos.Sincro.VersionPublicada version)
    {
        LblEstadoActualizacion.Text =
            "Descargando la versión nueva…";

        bool descargada =
            await ActualizacionMobileService
                .DescargarAsync(
                    version,
                    progreso =>
                        MainThread.BeginInvokeOnMainThread(
                            () =>
                                LblEstadoActualizacion.Text =
                                    "Descargando la versión nueva… "
                                    + progreso.ToString("P0")));

        if (!descargada)
        {
            LblEstadoActualizacion.Text =
                "No se pudo descargar la actualización.";

            return;
        }

        LblEstadoActualizacion.Text =
            "Abriendo el instalador…";

        if (ActualizacionMobileService.Instalar())
        {
            LblEstadoActualizacion.Text =
                "Sigue las indicaciones de Android para instalar la "
                + "versión v" + version.Numero + ".";
        }
        else
        {
            LblEstadoActualizacion.Text =
                "No se pudo abrir el instalador. Revisa que SCCosmos "
                + "tenga permiso para instalar aplicaciones.";
        }
    }


    private static string RecortarNotas(
        string notas)
    {
        string texto =
            (notas ?? "").Trim();

        if (texto.Length > 400)
        {
            texto =
                texto.Substring(0, 400) + "…";
        }

        return texto.Length == 0
            ? ""
            : texto + "\n\n";
    }

    // =========================================================
    // SINCRONIZACIÓN ENTRE DISPOSITIVOS
    // =========================================================

    private Microsoft.Maui.Dispatching.IDispatcherTimer?
        _timerSincro;


    private void CargarSincronizacion()
    {
        try
        {
            _autoguardando =
                true;

            SwSincroActivo.IsToggled =
                SincronizacionMobile.ConfiguracionActiva;

            TxtNombreSincro.Text =
                SincronizacionMobile.NombreDispositivo;

            TxtClaveSincro.Text =
                SincronizacionMobile.Clave;

            TxtDireccionesSincro.Text =
                SincronizacionMobile.DireccionesTexto;

            _autoguardando =
                false;

            RefrescarSincro();
        }
        catch
        {
            _autoguardando =
                false;
        }
    }


    private void RefrescarSincro()
    {
        try
        {
            LblEstadoSincro.Text =
                SincronizacionMobile.EstadoTexto;

            int personas =
                DatabaseHelper.ContarPersonasMobile();

            string ultima =
                SincronizacionMobile.UltimaRecepcion;

            LblDatosLocales.Text =
                ultima.Length == 0
                    ? $"Personas en este móvil: {personas} · Aún no se han recibido cambios de otro dispositivo."
                    : $"Personas en este móvil: {personas} · Última recepción de cambios: {ultima}.";

            BindableLayout.SetItemsSource(
                ListaDispositivosSincro,
                SincronizacionMobile.ObtenerDispositivosVista());
        }
        catch
        {
        }
    }


    private async void BtnRepararSincro_Click(
        object? sender,
        EventArgs e)
    {
        bool continuar =
            await DisplayAlert(
                "Re-sincronizar todo",
                "Se pedirá a los demás dispositivos su estado completo y se enviará el de este móvil. " +
                "Úsalo si aquí ves datos más antiguos que en los otros equipos. ¿Continuar?",
                "Sí, reparar",
                "Cancelar");

        if (!continuar)
        {
            return;
        }

        try
        {
            SincronizacionMobile.ReiniciarIntercambio();

            RefrescarSincro();

            await DisplayAlert(
                "Re-sincronización",
                "Hecho. Deja la app abierta y cerca de los otros dispositivos unos segundos: " +
                "los datos que faltaban irán llegando solos.",
                "Vale");
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                "Re-sincronización",
                "No se pudo reiniciar: " + ex.Message,
                "Vale");
        }
    }


    private void IniciarTimerSincro()
    {
        try
        {
            _timerSincro ??=
                Dispatcher.CreateTimer();

            _timerSincro.Interval =
                TimeSpan.FromSeconds(3);

            _timerSincro.Tick -=
                TimerSincro_Tick;

            _timerSincro.Tick +=
                TimerSincro_Tick;

            _timerSincro.Start();

            RefrescarSincro();
        }
        catch
        {
        }
    }


    protected override void OnDisappearing()
    {
        base.OnDisappearing();

        // Quien sale por el menú con el cursor aún en un campo no llega a
        // perder el foco: sin esto se perdería la clave o la dirección escrita.
        AplicarSincroAutomatico();

        try
        {
            _timerSincro?.Stop();
        }
        catch
        {
        }
    }


    private void TimerSincro_Tick(
        object? sender,
        EventArgs e)
    {
        RefrescarSincro();
    }


    /// <summary>
    /// Aplica los ajustes de sincronización (sin botón: se llama solo al
    /// cambiar el interruptor o al salir de los campos).
    /// </summary>
    private void AplicarSincroAutomatico()
    {
        try
        {
            if (_autoguardando)
            {
                return;
            }

            bool activoAntes =
                SincronizacionMobile.ConfiguracionActiva;

            SincronizacionMobile.ConfiguracionActiva =
                SwSincroActivo.IsToggled;

            string nombreNuevo =
                (TxtNombreSincro.Text ?? "").Trim();

            string claveNueva =
                (TxtClaveSincro.Text ?? "").Trim();

            string direccionesNuevas =
                (TxtDireccionesSincro.Text ?? "").Trim();

            bool cambio =
                activoAntes != SincronizacionMobile.ConfiguracionActiva
                || !string.Equals(
                    nombreNuevo,
                    SincronizacionMobile.NombreDispositivo,
                    StringComparison.Ordinal)
                || !string.Equals(
                    claveNueva,
                    SincronizacionMobile.Clave,
                    StringComparison.Ordinal)
                || !string.Equals(
                    direccionesNuevas,
                    SincronizacionMobile.DireccionesTexto.Trim(),
                    StringComparison.Ordinal);

            if (!cambio)
            {
                return;
            }

            SincronizacionMobile.NombreDispositivo =
                nombreNuevo;

            SincronizacionMobile.Clave =
                claveNueva;

            SincronizacionMobile.DireccionesTexto =
                direccionesNuevas;

            SincronizacionMobile.Aplicar();

            if (activoAntes != SincronizacionMobile.ConfiguracionActiva)
            {
                DatabaseHelper.AnotarActividadMobile(
                    "Configuración",
                    SincronizacionMobile.ConfiguracionActiva
                        ? "Activó la sincronización entre dispositivos"
                        : "Desactivó la sincronización entre dispositivos");
            }
            else
            {
                DatabaseHelper.AnotarActividadMobile(
                    "Configuración",
                    "Cambió los datos de sincronización (nombre o clave)");
            }

            RefrescarSincro();
        }
        catch
        {
        }
    }


    /// <summary>
    /// Desmarca o marca un dispositivo para no sincronizar con él.
    /// </summary>
    private void ChkDispositivo_Changed(
        object? sender,
        CheckedChangedEventArgs e)
    {
        try
        {
            if (_autoguardando)
            {
                return;
            }

            if (sender is CheckBox casilla
                && casilla.BindingContext is DispositivoSyncMobile dispositivo
                && dispositivo.Id.Length > 0)
            {
                SincronizacionMobile.EstablecerHabilitado(
                    dispositivo.Id,
                    dispositivo.Nombre,
                    e.Value);
            }
        }
        catch
        {
        }
    }

    private void CargarPerfil()
    {
        try
        {
            PickerPerfil.SelectedItem =
                PerfilAccesoService.EsHombre
                    ? PerfilAccesoService.PefilHombre
                    : (PerfilAccesoService.Configurado
                        ? PerfilAccesoService.PerfilEsposa
                        : PerfilAccesoService.PefilHombre);

            TxtCodigoPerfil.Text =
                PerfilAccesoService.CodigoValidado
                    ? PerfilAccesoService.MarcadorCodigo
                    : "";

            ActualizarPanelCodigoPerfil();
            ActualizarEstadoPerfil();
        }
        catch
        {
        }
    }

    /// <summary>
    /// El código de acceso es solo para el superintendente: el campo se
    /// oculta mientras el perfil seleccionado no sea «Hombre».
    /// </summary>
    private void ActualizarPanelCodigoPerfil()
    {
        bool esHombre =
            string.Equals(
                PickerPerfil.SelectedItem?.ToString(),
                PerfilAccesoService.PefilHombre,
                StringComparison.OrdinalIgnoreCase);

        PanelCodigoPerfil.IsVisible =
            esHombre;

        if (!esHombre)
        {
            TxtCodigoPerfil.Text = "";
        }
    }

    private void PickerPerfil_SelectedIndexChanged(
        object sender,
        EventArgs e)
    {
        ActualizarPanelCodigoPerfil();
    }

    private void TxtTomTomKey_Unfocused(
        object? sender,
        FocusEventArgs e)
    {
        try
        {
            TiempoViajeService.GuardarClaveTomTom(
                TxtTomTomKey.Text);

            ActualizarMensajeClavesViaje();
        }
        catch
        {
        }
    }


    private void TxtGmapsKey_Unfocused(
        object? sender,
        FocusEventArgs e)
    {
        try
        {
            TiempoViajeService.GuardarClaveGoogle(
                TxtGmapsKey.Text);

            ActualizarMensajeClavesViaje();
        }
        catch
        {
        }
    }


    // Qué se usa: Google Maps (la clave del móvil o la del PC) y, si no responde, TomTom.
    private void ActualizarMensajeClavesViaje()
    {
        bool google = TiempoViajeService.ObtenerClaveGoogle().Length > 0;
        bool tomTom = TiempoViajeService.ObtenerClaveTomTom().Length > 0;

        string delPc =
            TiempoViajeService.ObtenerClaveGoogleDeEsteMovil().Length > 0
                ? ""
                : " (con la clave del PC)";

        LblGmapsGuardada.Text =
            google && tomTom && TiempoViajeService.GoogleNoResponde
                ? $"Google Maps{delPc} no responde (¿la clave sin la Routes API activada?): ahora se usa TomTom, con tráfico."
            : google
                ? $"Se usa Google Maps{delPc}, con tráfico" + (tomTom ? "; si no responde, TomTom." : ".")
                : tomTom
                    ? "Se usa TomTom, con tráfico."
                    : "Sin clave: el tiempo de viaje no se mostrará.";
    }


    private void ActualizarEstadoPerfil()
    {
        bool completo =
            PerfilAccesoService.AccesoCompleto;

        LblPerfilEstado.TextColor =
            completo
                ? Colors.LightGreen
                : Colors.Orange;

        LblPerfilEstado.Text =
            completo
                ? "Acceso completo a todas las funciones."
                : "Acceso limitado: Inicio, Calendario, Personas y " +
                  "Configuración.";

        AplicarPerfilAccesoConfiguracion();

        // El permiso es de quien usa el dispositivo: cambia con el perfil.
        PintarPermisoTareas();
    }


    // Si el cónyuge puede ver mis tareas no compartidas. Se sincroniza para
    // que su app sepa si puede enseñarlas; lo suyo lo decide en su móvil.
    private void PintarPermisoTareas()
    {
        string clave =
            SCCosmos.Sincro.TareasConyuge.ClavePermiso(
                DatabaseHelper.UsuarioTareas());

        bool permite =
            SCCosmos.Sincro.TareasConyuge.Permite(
                DatabaseHelper.ObtenerConfiguracion(clave, ""));

        string nombre =
            DatabaseHelper.NombreConyugeTareas();

        // «☑ Permitir…» / «☐ Permitir…»: el símbolo lo dice; el apagado solo acompaña.
        BtnPermitirTareas.Text =
            (permite ? "☑ " : "☐ ") + "Permitir que " + nombre + " vea mis tareas";

        BtnPermitirTareas.Opacity =
            permite ? 1 : 0.6;

        LblPermitirTareas.Text =
            permite
                ? "Puede ver todas tus tareas desde su app."
                : "Solo ve las compartidas.";
    }

    private void BtnPermitirTareas_Clicked(
        object? sender,
        EventArgs e)
    {
        string clave =
            SCCosmos.Sincro.TareasConyuge.ClavePermiso(
                DatabaseHelper.UsuarioTareas());

        bool permite =
            SCCosmos.Sincro.TareasConyuge.Permite(
                DatabaseHelper.ObtenerConfiguracion(clave, ""));

        try
        {
            DatabaseHelper.GuardarConfiguracion(
                clave,
                SCCosmos.Sincro.TareasConyuge.ValorPermiso(!permite));
        }
        catch
        {
        }

        PintarPermisoTareas();
    }


    /// <summary>
    /// La esposa del SC no ve el JW Hub ni los datos del superintendente y
    /// del circuito: solo su propio nombre.
    /// </summary>
    private void AplicarPerfilAccesoConfiguracion()
    {
        bool completo =
            PerfilAccesoService.AccesoCompleto;

        TituloJwHub.IsVisible = completo;
        PanelJwHub.IsVisible = completo;

        PanelDatosSC.IsVisible = completo;
        PanelDatosSCFinal.IsVisible = completo;
    }

    private async void BtnGuardarPerfil_Click(
        object sender,
        EventArgs e)
    {
        try
        {
            string rol =
                PickerPerfil.SelectedItem?.ToString()
                ?? PerfilAccesoService.PefilHombre;

            PerfilAccesoService.EstablecerRol(
                rol);

            if (PerfilAccesoService.EsHombre)
            {
                string escrito =
                    (TxtCodigoPerfil.Text ?? "")
                        .Trim();

                // El marcador significa "ya validado": no se vuelve a
                // comprobar (el código real ya no se muestra).
                if (!string.Equals(
                        escrito,
                        PerfilAccesoService.MarcadorCodigo,
                        StringComparison.Ordinal))
                {
                    PerfilAccesoService.ValidarCodigo(
                        escrito);
                }
            }

            ActualizarEstadoPerfil();

            (Shell.Current as AppShell)
                ?.AplicarPerfilAcceso();

            await DisplayAlert(
                "Perfil de usuario",
                PerfilAccesoService.AccesoCompleto
                    ? "Guardado. Acceso completo."
                    : "Guardado. Acceso limitado a Inicio, Calendario, " +
                      "Personas y Configuración.",
                "Aceptar");
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                "Perfil",
                "No se pudo guardar: " + ex.Message,
                "Aceptar");
        }
    }

    // Los datos que se guardan solos y se sincronizan: solo los que se cambian a mano.
    private readonly SCCosmos.Sincro.CamposConfiguracion _campos =
        new(clave => DatabaseHelper.ObtenerConfiguracion(clave, ""), (clave, valor) => DatabaseHelper.GuardarConfiguracion(clave, valor));

    private void CargarDatosGlobales()
    {
        try
        {
            _autoguardando =
                true;

            TxtNombreSC.Text =
                _campos.Leer("NombreSC");

            TxtApellidoSC.Text =
                _campos.Leer("ApellidoSC");

            TxtNombreEsposaSC.Text =
                _campos.Leer("NombreEsposaSC");

            TxtApellidoEsposaSC.Text =
                _campos.Leer("ApellidoEsposaSC");

            FechaNacimientoEsposa.Date =
                SCCosmos.Sincro.RequisitoHoras.LeerNacimiento(
                    _campos.Leer(SCCosmos.Sincro.RequisitoHoras.ClaveNacimientoEsposa));

            PickerMedioDiaLibre.ItemsSource ??=
                SCCosmos.Sincro.ProgramaWeb.OpcionesMedioDiaLibre;

            PickerMedioDiaLibre.SelectedItem =
                SCCosmos.Sincro.ProgramaWeb.MedioDiaLibre(
                    DatabaseHelper.ObtenerConfiguracion(SCCosmos.Sincro.ProgramaWeb.ClaveMedioDiaLibre, ""));

            PintarDiasComida(
                SCCosmos.Sincro.ProgramaWeb.DiasComida(
                    DatabaseHelper.ObtenerConfiguracion(SCCosmos.Sincro.ProgramaWeb.ClaveDiasComida, "")));

            PintarMaximosFacetas();

            PintarServidorFormulario(
                SCCosmos.Sincro.ProgramaWeb.NormalizarDireccion(
                    DatabaseHelper.ObtenerConfiguracion(SCCosmos.Sincro.ProgramaWeb.ClaveServidor, "")));

            TxtNumCircuito.Text =
                _campos.Leer("NumeroCircuito");

            TxtRutaArchivoCircuito.Text =
                _campos.Leer("RutaArchivoCircuito");

            _autoguardando =
                false;
        }
        catch (Exception ex)
        {
            _autoguardando =
                false;

            LblResultadoGlobal.TextColor =
                Colors.OrangeRed;

            LblResultadoGlobal.Text =
                "No se pudieron leer los datos: " + ex.Message;
        }
    }

    /// <summary>
    /// Guarda los datos del circuito (sin botones: se llama solo al
    /// salir de cada campo).
    /// </summary>
    private void GuardarDatosGlobales()
    {
        try
        {
            if (_autoguardando)
            {
                return;
            }

            _campos.Guardar("NombreSC", TxtNombreSC.Text);
            _campos.Guardar("ApellidoSC", TxtApellidoSC.Text);
            _campos.Guardar("NombreEsposaSC", TxtNombreEsposaSC.Text);
            _campos.Guardar("ApellidoEsposaSC", TxtApellidoEsposaSC.Text);
            _campos.Guardar(
                SCCosmos.Sincro.RequisitoHoras.ClaveNacimientoEsposa,
                SCCosmos.Sincro.RequisitoHoras.EscribirNacimiento(FechaNacimientoEsposa.Date));
            _campos.Guardar("NumeroCircuito", TxtNumCircuito.Text);
            _campos.Guardar("RutaArchivoCircuito", TxtRutaArchivoCircuito.Text);

            LblResultadoGlobal.TextColor =
                Colors.LightGreen;

            LblResultadoGlobal.Text =
                "✓ Guardado automáticamente.";
        }
        catch (Exception ex)
        {
            LblResultadoGlobal.TextColor =
                Colors.OrangeRed;

            LblResultadoGlobal.Text =
                "✗ No se pudieron guardar: " + ex.Message;
        }
    }


    // Deja sin fecha de nacimiento a la esposa (requisito de 50 h).
    private void BtnQuitarNacimiento_Clicked(
        object sender,
        EventArgs e)
    {
        FechaNacimientoEsposa.Date = null;

        GuardarDatosGlobales();
    }


    // =========================================================
    // DÍAS QUE COMÉIS CON LA CONGREGACIÓN (☑ activado, ☐ no)
    // Solo se guarda al pulsar un día: sin tocarlos valen todos y
    // no viaja nada que pise lo del otro dispositivo.
    // =========================================================

    private readonly HashSet<string> _diasComida = new();

    // Servidor del formulario de los ancianos: se guarda solo al pulsar «Guardar»,
    // porque cambia los enlaces de todos los dispositivos.
    private void PintarServidorFormulario(
        string elegido)
    {
        TxtServidorFormulario.Text =
            elegido;

        if (elegido.Length > 0)
        {
            LblEstadoServidor.Text =
                "Los enlaces, se creen en este móvil o en el PC, llevan a esta dirección. " +
                "Ese equipo tiene que tener SCCosmos abierto y estar publicado en Internet.";

            return;
        }

        string ultimo =
            SCCosmos.Sincro.ProgramaWeb.NormalizarDireccion(
                DatabaseHelper.ObtenerConfiguracion(SCCosmos.Sincro.ProgramaWeb.ClaveDireccion, ""));

        LblEstadoServidor.Text =
            "Sin elegir: se usa el último PC que creó un enlace" +
            (ultimo.Length > 0 ? $" ({ultimo})." : " (todavía ninguno).");
    }

    private static string DireccionEnlacesActual() =>
        SCCosmos.Sincro.ProgramaWeb.DireccionEnlaces(
            clave => DatabaseHelper.ObtenerConfiguracion(clave, ""));

    private void BtnGuardarServidor_Clicked(
        object sender,
        EventArgs e)
    {
        string escrito =
            (TxtServidorFormulario.Text ?? "").Trim();

        string normalizada =
            SCCosmos.Sincro.ProgramaWeb.NormalizarDireccion(escrito);

        if (escrito.Length > 0
            && normalizada.Length == 0)
        {
            LblEstadoServidor.Text =
                "✗ Escribe solo la dirección del servidor, sin rutas. Por ejemplo: https://mi-pc.tailxxxx.ts.net";

            return;
        }

        try
        {
            string antes =
                DireccionEnlacesActual();

            DatabaseHelper.GuardarConfiguracion(
                SCCosmos.Sincro.ProgramaWeb.ClaveServidor,
                normalizada);

            // Los equipos aún sin actualizar leen esta otra: que también lleve al servidor elegido.
            if (normalizada.Length > 0)
            {
                DatabaseHelper.GuardarConfiguracion(
                    SCCosmos.Sincro.ProgramaWeb.ClaveDireccion,
                    normalizada);
            }

            PintarServidorFormulario(
                normalizada);

            string ahora =
                DireccionEnlacesActual();

            // Los enlaces ya enviados llevan la dirección anterior: ese equipo los
            // reenvía al servidor nuevo mientras tenga SCCosmos abierto.
            if (antes.Length > 0
                && ahora.Length > 0
                && !string.Equals(antes, ahora, StringComparison.OrdinalIgnoreCase))
            {
                LblEstadoServidor.Text +=
                    $"\n\nLos enlaces ya enviados (con {antes}) siguen valiendo mientras ese equipo tenga SCCosmos abierto: " +
                    "los manda solos al servidor nuevo. Si se va a apagar, reenvía los enlaces a los ancianos.";
            }
        }
        catch (Exception ex)
        {
            LblEstadoServidor.Text =
                "✗ No se pudo guardar: " + ex.Message;
        }
    }

    private void PintarDiasComida(
        IEnumerable<string> activos)
    {
        _diasComida.Clear();
        _diasComida.UnionWith(activos);

        if (GridDiasComida.Children.Count == 0)
        {
            string[] dias =
                SCCosmos.Sincro.ProgramaWeb.DiasComidaPosibles;

            for (int i = 0; i < dias.Length; i++)
            {
                var boton = new Button
                {
                    ClassId = dias[i],
                    FontSize = 13,
                    HeightRequest = 38,
                    Padding = new Thickness(0),
                    CornerRadius = 8,
                    BackgroundColor = ColorDelTema("SuperficieAlta", Colors.DimGray),
                    TextColor = ColorDelTema("TextoPrincipal", Colors.White)
                };

                boton.Clicked += BtnDiaComida_Clicked;

                Grid.SetColumn(boton, i);
                GridDiasComida.Children.Add(boton);
            }
        }

        foreach (Button boton in GridDiasComida.Children.OfType<Button>())
        {
            bool activo =
                _diasComida.Contains(boton.ClassId);

            // «☑ Mié» / «☐ Mié»: el símbolo lo dice; el apagado solo acompaña.
            boton.Text =
                (activo ? "☑ " : "☐ ") + boton.ClassId[..3];

            boton.Opacity =
                activo ? 1 : 0.6;
        }
    }

    private void BtnDiaComida_Clicked(
        object? sender,
        EventArgs e)
    {
        if (sender is not Button { ClassId: { Length: > 0 } dia })
        {
            return;
        }

        if (!_diasComida.Remove(dia))
        {
            _diasComida.Add(dia);
        }

        var activos =
            new List<string>(_diasComida);

        PintarDiasComida(activos);

        try
        {
            DatabaseHelper.GuardarConfiguracion(
                SCCosmos.Sincro.ProgramaWeb.ClaveDiasComida,
                SCCosmos.Sincro.ProgramaWeb.TextoDiasComida(activos));

            LblResultadoGlobal.TextColor =
                Colors.LightGreen;

            LblResultadoGlobal.Text =
                "✓ Guardado automáticamente.";
        }
        catch (Exception ex)
        {
            LblResultadoGlobal.TextColor =
                Colors.OrangeRed;

            LblResultadoGlobal.Text =
                "✗ No se pudo guardar: " + ex.Message;
        }
    }

    // =========================================================
    // MÁXIMO DE SALIDAS CON CADA ACTIVIDAD (formulario de los
    // ancianos). Solo se guarda al elegir, como los días.
    // =========================================================

    private void PintarMaximosFacetas()
    {
        if (GridMaximosFacetas.Children.Count == 0)
        {
            string[] facetas = SCCosmos.Sincro.ProgramaWeb.Facetas;

            for (int i = 0; i < facetas.Length; i++)
            {
                var opciones = new List<string> { "Sin límite" };

                for (int n = 1; n <= SCCosmos.Sincro.ProgramaWeb.MaxSalidasFaceta; n++)
                {
                    opciones.Add(n == 1 ? "1 salida" : $"{n} salidas");
                }

                var picker = new Picker
                {
                    Title = facetas[i],
                    ClassId = facetas[i],
                    ItemsSource = opciones,
                    TextColor = ColorDelTema("TextoPrincipal", Colors.White)
                };

                picker.SelectedIndexChanged += PickerMaximoFaceta_SelectedIndexChanged;

                var celda = new VerticalStackLayout
                {
                    Children =
                    {
                        new Label { Text = facetas[i], FontSize = 11, TextColor = ColorDelTema("TextoTerciario", Colors.Gray) },
                        picker
                    }
                };

                GridMaximosFacetas.Add(celda, i % 2, i / 2);
            }

            while (GridMaximosFacetas.RowDefinitions.Count < (facetas.Length + 1) / 2)
            {
                GridMaximosFacetas.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            }
        }

        foreach (VerticalStackLayout celda in GridMaximosFacetas.Children.OfType<VerticalStackLayout>())
        {
            var picker = (Picker)celda.Children[1];
            picker.SelectedIndex = SCCosmos.Sincro.ProgramaWeb.MaximoFaceta(
                DatabaseHelper.ObtenerConfiguracion(SCCosmos.Sincro.ProgramaWeb.ClaveMaximoFaceta(picker.ClassId), ""));
        }
    }

    private void PickerMaximoFaceta_SelectedIndexChanged(
        object? sender,
        EventArgs e)
    {
        if (_autoguardando
            || sender is not Picker { ClassId: { Length: > 0 } faceta, SelectedIndex: >= 0 } picker)
        {
            return;
        }

        try
        {
            // «0»: sin límite.
            DatabaseHelper.GuardarConfiguracion(
                SCCosmos.Sincro.ProgramaWeb.ClaveMaximoFaceta(faceta),
                picker.SelectedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));

            LblResultadoGlobal.TextColor =
                Colors.LightGreen;

            LblResultadoGlobal.Text =
                "✓ Guardado automáticamente.";
        }
        catch (Exception ex)
        {
            LblResultadoGlobal.TextColor =
                Colors.OrangeRed;

            LblResultadoGlobal.Text =
                "✗ No se pudo guardar: " + ex.Message;
        }
    }

    private static Color ColorDelTema(
        string clave,
        Color porDefecto) =>
        Application.Current?.Resources.TryGetValue(clave, out object? valor) == true
        && valor is Color color
            ? color
            : porDefecto;


    // =========================================================
    // AUTOGUARDADO (SIN BOTONES)
    // =========================================================

    private bool _autoguardando;

    private void HookAutoguardado()
    {
        foreach (Entry campo in
                 new Entry[]
                 {
                     TxtNombreSC,
                     TxtApellidoSC,
                     TxtNombreEsposaSC,
                     TxtApellidoEsposaSC,
                     TxtNumCircuito,
                     TxtRutaArchivoCircuito
                 })
        {
            campo.Unfocused +=
                (s, e) => GuardarDatosGlobales();
        }

        FechaNacimientoEsposa.DateSelected +=
            (s, e) => GuardarDatosGlobales();

        // El medio día libre solo se guarda al elegirlo: sin elegir vale el
        // de por defecto y no viaja nada que pise el del otro dispositivo.
        PickerMedioDiaLibre.SelectedIndexChanged +=
            (s, e) =>
            {
                if (_autoguardando
                    || PickerMedioDiaLibre.SelectedItem is not string medioDia)
                {
                    return;
                }

                try
                {
                    DatabaseHelper.GuardarConfiguracion(
                        SCCosmos.Sincro.ProgramaWeb.ClaveMedioDiaLibre,
                        medioDia);

                    LblResultadoGlobal.TextColor =
                        Colors.LightGreen;

                    LblResultadoGlobal.Text =
                        "✓ Guardado automáticamente.";
                }
                catch (Exception ex)
                {
                    LblResultadoGlobal.TextColor =
                        Colors.OrangeRed;

                    LblResultadoGlobal.Text =
                        "✗ No se pudo guardar: " + ex.Message;
                }
            };

        TxtNombreSincro.Unfocused +=
            (s, e) => AplicarSincroAutomatico();

        TxtClaveSincro.Unfocused +=
            (s, e) => AplicarSincroAutomatico();

        TxtDireccionesSincro.Unfocused +=
            (s, e) => AplicarSincroAutomatico();

        SwSincroActivo.Toggled +=
            (s, e) => AplicarSincroAutomatico();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        IniciarTimerSincro();

        // Si la sincronización automática ya estaba activada
        // (por ejemplo, tras actualizar/reinstalar una versión
        // sobre la anterior), comprobamos también el permiso
        // de notificaciones antes de volver a programarla.
        if (JwHubAutoSettings.Activo)
        {
            bool permisoNotificaciones =
                await AsegurarPermisoNotificacionesAsync(
                    mostrarAvisoSiDenegado: false);

            if (!permisoNotificaciones)
            {
                JwHubAutoSettings.Activo =
                    false;

                JwHubAutoScheduler
                    .Cancelar();

                _cargandoConfiguracionJwHub =
                    true;

                SwJwHubAutomatico.IsToggled =
                    false;

                _cargandoConfiguracionJwHub =
                    false;
            }
            else if (JwHubAutoScheduler
                         .PuedeProgramarExactamente)
            {
                JwHubAutoScheduler
                    .ProgramarSiguiente();
            }
        }

        ActualizarTextoJwHubAuto();
        ActualizarEstadoSesionJwHub();
    }

    private void CargarConfiguracionJwHub()
    {
        _cargandoConfiguracionJwHub =
            true;

        SwJwHubAutomatico.IsToggled =
            JwHubAutoSettings.Activo;

        HoraJwHub.Time =
            JwHubAutoSettings.Hora;

        _cargandoConfiguracionJwHub =
            false;

        ActualizarTextoJwHubAuto();
    }

    private async void SwJwHubAutomatico_Toggled(
        object sender,
        ToggledEventArgs e)
    {
        if (_cargandoConfiguracionJwHub)
            return;

        // =====================================================
        // DESACTIVAR
        // =====================================================

        if (!e.Value)
        {
            JwHubAutoSettings.Activo =
                false;

            JwHubAutoScheduler
                .Cancelar();

            ActualizarTextoJwHubAuto();

            return;
        }

        // =====================================================
        // ACTIVAR
        //
        // Primero pedimos permiso para notificaciones.
        //
        // Android 13+ no muestra notificaciones de una app
        // recién instalada hasta que el usuario concede
        // POST_NOTIFICATIONS.
        // =====================================================

        bool permisoNotificaciones =
            await AsegurarPermisoNotificacionesAsync(
                mostrarAvisoSiDenegado: true);

        if (!permisoNotificaciones)
        {
            JwHubAutoSettings.Activo =
                false;

            JwHubAutoScheduler
                .Cancelar();

            _cargandoConfiguracionJwHub =
                true;

            SwJwHubAutomatico.IsToggled =
                false;

            _cargandoConfiguracionJwHub =
                false;

            ActualizarTextoJwHubAuto();

            return;
        }

        JwHubAutoSettings.Activo =
            true;

        JwHubAutoSettings.Hora =
            HoraJwHub.Time
            ?? new TimeSpan(
                3,
                0,
                0);

        // =====================================================
        // PERMISO DE ALARMAS EXACTAS
        // =====================================================

        if (!JwHubAutoScheduler
                .PuedeProgramarExactamente)
        {
            await DisplayAlert(
                "Permiso necesario",
                "Android necesita permiso para que SCCosmos " +
                "pueda iniciar la sincronización automáticamente " +
                "a la hora elegida. En la siguiente pantalla " +
                "permite Alarmas y recordatorios para SCCosmos.",
                "Continuar");

            JwHubAutoScheduler
                .SolicitarPermiso();

            ActualizarTextoJwHubAuto();

            return;
        }

        // =====================================================
        // PROGRAMAR
        // =====================================================

        JwHubAutoScheduler
            .ProgramarSiguiente();

        ActualizarTextoJwHubAuto();
    }

    private void HoraJwHub_PropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (_cargandoConfiguracionJwHub)
            return;

        if (e.PropertyName !=
            nameof(TimePicker.Time))
        {
            return;
        }

        JwHubAutoSettings.Hora =
            HoraJwHub.Time
            ?? new TimeSpan(
                3,
                0,
                0);

        if (JwHubAutoSettings.Activo &&
            JwHubAutoScheduler
                .PuedeProgramarExactamente)
        {
            JwHubAutoScheduler
                .ProgramarSiguiente();
        }

        ActualizarTextoJwHubAuto();
    }

    private void ActualizarTextoJwHubAuto()
    {
        if (!JwHubAutoSettings.Activo)
        {
            LblEstadoJwHubAuto.Text =
                "Desactivada";

            return;
        }

        LblEstadoJwHubAuto.Text =
            $"Activa · Todos los días a las " +
            $"{JwHubAutoSettings.Hora:hh\\:mm}";
    }

    private async void BtnSesionJwHub_Click(
        object sender,
        EventArgs e)
    {
        await Navigation.PushAsync(
            new JwHubLoginPage());
    }

    private void ActualizarEstadoSesionJwHub()
    {
        if (!JwHubSessionState.SesionConfigurada)
        {
            LblSesionJwHub.Text =
                "No hay una sesión válida comprobada.";

            LblSesionJwHub.TextColor =
                Colors.Orange;

            return;
        }

        LblSesionJwHub.Text =
            string.IsNullOrWhiteSpace(
                JwHubSessionState.UltimaValidacion)

                ? "Sesión configurada."

                : $"Sesión comprobada: " +
                  $"{JwHubSessionState.UltimaValidacion}";

        LblSesionJwHub.TextColor =
            Colors.LightGreen;
    }

    // =========================================================
    // PERMISO DE NOTIFICACIONES
    //
    // Android 13 (API 33) y posteriores requieren permiso
    // explícito del usuario para mostrar notificaciones.
    //
    // En Android anteriores este permiso se considera concedido.
    // =========================================================

    private async Task<bool>
        AsegurarPermisoNotificacionesAsync(
            bool mostrarAvisoSiDenegado)
    {
#if ANDROID

        try
        {
            PermissionStatus estado =
                await Permissions
                    .CheckStatusAsync<
                        Permissions.PostNotifications>();

            if (estado ==
                PermissionStatus.Granted)
            {
                return true;
            }

            estado =
                await Permissions
                    .RequestAsync<
                        Permissions.PostNotifications>();

            if (estado ==
                PermissionStatus.Granted)
            {
                return true;
            }

            if (mostrarAvisoSiDenegado)
            {
                await DisplayAlert(
                    "Notificaciones desactivadas",
                    "SCCosmos necesita permiso para mostrarte " +
                    "un aviso cuando la sincronización automática " +
                    "detecte conflictos, altas, bajas o una " +
                    "incidencia.\n\n" +
                    "La sincronización automática permanecerá " +
                    "desactivada hasta que permitas las " +
                    "notificaciones para SCCosmos.",
                    "Aceptar");
            }

            return false;
        }
        catch
        {
            if (mostrarAvisoSiDenegado)
            {
                await DisplayAlert(
                    "Permiso de notificaciones",
                    "No se pudo comprobar el permiso de " +
                    "notificaciones. La sincronización automática " +
                    "no se activará para evitar que SCCosmos " +
                    "termine una revisión sin poder avisarte.",
                    "Aceptar");
            }

            return false;
        }

#else

        return true;

#endif
    }
}
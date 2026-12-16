using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SCCosmos
{
    public partial class SyncJsonWindow : Window
    {
        private string _congreCodigo;
        private string _mesReferencia; // Añadido para el control temporal (Viaje en el tiempo)
        private List<PersonaJson> _listaJson;

        // Por el nombre de la tarjeta: la ficha que le corresponde y las que el usuario ya ha decidido.
        private readonly Dictionary<string, int> _fichaPorTarjeta = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _fichasDecididas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private List<TerritorioJSON> _listaTerritorios;

        private List<SyncItem> _conflictos = new List<SyncItem>();
        private List<SyncItem> _nuevos = new List<SyncItem>();
        private List<SyncItem> _bajas = new List<SyncItem>();
        private List<SyncItem> _iguales = new List<SyncItem>();

        // Ahora pide el mes de referencia, igual que SyncHubWindow
        public SyncJsonWindow(string congreCodigo, List<PersonaJson> listaPersonas, List<TerritorioJSON> listaTerritorios, string mesReferencia = null)
        {
            InitializeComponent();
            _congreCodigo = congreCodigo;
            // La tarjeta más reciente, primero: es la que se compara con la ficha y, al finalizar,
            // la que pone el nombre y los datos (las demás solo añaden su actividad).
            _listaJson = (listaPersonas ?? new List<PersonaJson>())
                .OrderByDescending(Anio)
                .ToList();
            _listaTerritorios = listaTerritorios;
            _mesReferencia = mesReferencia ?? DateTime.Now.ToString("yyyy-MM");

            // Normalizamos las fechas del S-21 una sola vez al entrar. De este modo
            // tanto la comparación como cualquier guardado posterior usan dd/MM/yyyy.
            foreach (var personaJson in _listaJson)
            {
                if (personaJson == null) continue;
                personaJson.FechaNacimiento = FormatearFechaS21(personaJson.FechaNacimiento);
                personaJson.FechaBautismo = FormatearFechaS21(personaJson.FechaBautismo);
            }

            AnalizarDatos();
        }

        // Fichas que ya existían antes de esta importación. Son las únicas
        // que se ofrecen para vincular: las que se van añadiendo desde el
        // JSON en esta misma sesión no deben aparecer como candidatas.
        private List<Persona> _personasExistentes = new List<Persona>();

        private void AnalizarDatos()
        {
            // 1. Obtenemos todos los publicadores ACTIVOS de la BD (Solo las Raíces actuales, no los históricos)
            var personasDB = DatabaseHelper.ObtenerPersonasPorCongregacion(_congreCodigo)
                .Where(p => string.IsNullOrEmpty(p.FechaEliminacion) || ParsearFechaSegura(p.FechaEliminacion) > DateTime.Now)
                .ToList();

            _personasExistentes = personasDB.ToList();

            var procesadosDB = new HashSet<int>();

            // Una persona puede venir en varios años de servicio (una
            // tarjeta por año), a veces con el nombre escrito de otra forma
            // («( EJEMPLO . ) ANA» y «( EJEMPLO ) ANA»): es una sola fila y
            // una sola ficha, y la actividad de cada año se guarda al finalizar.
            foreach (var tarjetas in AgruparTarjetas(_listaJson))
            {
                // Convierte el JSON en un objeto Persona "falso" para usarlo luego en la fusión
                Persona personaDesdeJson = ConvertirJsonAPersona(tarjetas[0]);

                Persona matchDB = null;

                foreach (var tarjeta in tarjetas)
                {
                    matchDB = BuscarFicha(personasDB, procesadosDB, tarjeta);

                    if (matchDB != null)
                    {
                        break;
                    }
                }

                var item = new SyncItem { PersonaDB = matchDB, PersonaFakeJSON = personaDesdeJson };
                item.Tarjetas.AddRange(tarjetas);

                if (matchDB != null)
                {
                    procesadosDB.Add(matchDB.Id);
                    AsignarFicha(item, matchDB.Id);
                    item.NombreVisual = matchDB.NombreComun;

                    // Comprobamos si hay algún dato distinto (Conflicto) o si son idénticos
                    if (HayConflicto(matchDB, personaDesdeJson))
                    {
                        item.Descripcion = "Algunos datos del JSON no coinciden con la BD.";
                        _conflictos.Add(item);
                    }
                    else
                    {
                        item.Descripcion = "Ficha idéntica. Se actualizará la actividad en segundo plano.";
                        _iguales.Add(item);
                    }
                }
                else
                {
                    // No está en la BD -> Es NUEVO
                    item.NombreVisual = personaDesdeJson.Nombre;
                    item.Descripcion = "Aparece en el JSON pero no está en el programa.";
                    _nuevos.Add(item);
                }
            }

            // Los que están en la BD pero no han sido procesados por el JSON -> BAJAS
            foreach (var dbItem in personasDB)
            {
                if (!procesadosDB.Contains(dbItem.Id) && dbItem.TieneOrigenS21)
                {
                    _bajas.Add(new SyncItem { PersonaDB = dbItem, PersonaFakeJSON = null, NombreVisual = dbItem.NombreComun, Descripcion = "No aparece en el JSON S-21. ¿Se ha mudado o borrado?" });
                }
            }

            BuscarSugerencias();
            ActualizarListasUI();
        }

        // ========================================================
        // TARJETAS DE LA MISMA PERSONA
        // ========================================================

        // El año de servicio de la tarjeta («2026»); 0 si no lo trae.
        private static int Anio(PersonaJson tarjeta) =>
            int.TryParse(System.Text.RegularExpressions.Regex.Match(tarjeta?.AnioServicio ?? "", @"\d{4}").Value, out int anio) ? anio : 0;

        // ¿Las fechas y el sexo pueden ser de la misma persona? Lo que falta no lo descarta.
        private static bool Encajan(string nacimientoA, string bautismoA, string sexoA, string nacimientoB, string bautismoB, string sexoB) =>
            SCCosmos.Sincro.NombresPersona.FechasCompatibles(nacimientoA, nacimientoB)
            && SCCosmos.Sincro.NombresPersona.FechasCompatibles(bautismoA, bautismoB)
            && (string.IsNullOrWhiteSpace(sexoA) || string.IsNullOrWhiteSpace(sexoB)
                || string.Equals(sexoA.Trim(), sexoB.Trim(), StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Las tarjetas, por persona: con el mismo nombre o con el nombre escrito de otra forma
        /// (puntuación, espacios, tildes, orden, «Mª» por «María»), si las fechas y el sexo
        /// encajan y son de años distintos (dos tarjetas del mismo año son dos personas).
        /// </summary>
        private static List<List<PersonaJson>> AgruparTarjetas(IEnumerable<PersonaJson> tarjetas)
        {
            var grupos = new List<List<PersonaJson>>();

            foreach (var tarjeta in tarjetas)
            {
                if (tarjeta == null) continue;

                string nombre = (tarjeta.Nombre ?? "").Trim();

                var grupo = nombre.Length == 0 ? null : grupos.FirstOrDefault(g =>
                    g.Any(o => string.Equals((o.Nombre ?? "").Trim(), nombre, StringComparison.OrdinalIgnoreCase))
                    || (g.All(o => Anio(o) != Anio(tarjeta))
                        && g.Any(o => SCCosmos.Sincro.NombresPersona.Equivalentes(o.Nombre, nombre)
                                      && Encajan(o.FechaNacimiento, o.FechaBautismo, o.Sexo, tarjeta.FechaNacimiento, tarjeta.FechaBautismo, tarjeta.Sexo))));

                if (grupo != null) grupo.Add(tarjeta);
                else grupos.Add(new List<PersonaJson> { tarjeta });
            }

            return grupos;
        }

        // La ficha de la tarjeta: con el mismo nombre (completo o de JW Hub) o, si solo hay una
        // así y las fechas encajan, con las mismas palabras en otro orden o sin acentos.
        private static Persona BuscarFicha(List<Persona> personasDB, HashSet<int> procesadosDB, PersonaJson tarjeta) =>
            personasDB.FirstOrDefault(p =>
                string.Equals(p.Nombre, tarjeta.Nombre, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(p.NombreJWHub) &&
                 string.Equals(p.NombreJWHub, tarjeta.Nombre, StringComparison.OrdinalIgnoreCase)))
            ?? SCCosmos.Sincro.NombresPersona.BuscarUnica(
                personasDB.Where(p => !procesadosDB.Contains(p.Id)),
                tarjeta.Nombre,
                tarjeta.FechaNacimiento,
                tarjeta.FechaBautismo,
                p => (p.Nombre, p.NombreJWHub, p.FechaNacimiento, p.FechaBautismo));

        // Todas las tarjetas de la fila, a esa ficha.
        private void AsignarFicha(SyncItem item, int personaId)
        {
            foreach (string nombre in item.NombresTarjetas)
            {
                _fichaPorTarjeta[nombre] = personaId;
            }
        }

        /// <summary>
        /// Con quién se puede unir una persona nueva: solo quien ya está en la base de datos (con
        /// tarjeta, encontrada o añadida ahora, o sin ella en este S-21). Otra nueva sin añadir, no:
        /// primero se añade una de las dos. Por porcentaje de similitud, de más a menos.
        /// </summary>
        public List<CandidatoUnion> Candidatos(SyncItem item)
        {
            var principal = item.Tarjetas.FirstOrDefault();
            var nombres = item.NombresTarjetas.ToList();
            var conFicha = new HashSet<int>(_conflictos.Concat(_iguales).Select(i => i.IdFicha));

            CandidatoUnion Candidato(SyncItem otro, Persona ficha, string donde, IEnumerable<string> suyos)
            {
                var lista = suyos.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
                bool otroSexo = principal != null && !Encajan(null, null, principal.Sexo, null, null, ficha.Sexo);
                bool encajan = principal == null || Encajan(principal.FechaNacimiento, principal.FechaBautismo, principal.Sexo, ficha.FechaNacimiento, ficha.FechaBautismo, ficha.Sexo);
                bool mismoNombre = lista.Any(o => nombres.Any(n => SCCosmos.Sincro.NombresPersona.Equivalentes(n, o)));

                // El porcentaje, por el nombre (en cualquier orden, sin tildes, «Mª» por «María»); si el
                // sexo o las fechas no encajan, baja: un matrimonio comparte apellidos y no es la misma.
                int nombre = mismoNombre ? 100 : lista
                    .SelectMany(o => nombres.Select(n => SCCosmos.Sincro.ConvertidorContactos.Parecido(
                        SCCosmos.Sincro.NombresPersona.Clave(n), SCCosmos.Sincro.NombresPersona.Clave(o))))
                    .DefaultIfEmpty(0)
                    .Max();

                return new CandidatoUnion
                {
                    Item = otro,
                    Ficha = otro == null ? ficha : null,
                    OtroSexo = otroSexo,
                    Similitud = encajan ? nombre : nombre * 3 / 4,
                    // La que se propone con «Unir»: el mismo nombre escrito de otra forma o con una letra distinta.
                    PuedeSerLaMisma = encajan && (mismoNombre || lista.Any(o => nombres.Any(n => SCCosmos.Sincro.NombresPersona.UnaLetraDistinta(n, o)))),
                    Texto = $"{(otro?.NombreVisual ?? ficha.NombreComun ?? ficha.Nombre)}   ({donde}{(otroSexo ? "; otro sexo" : encajan ? "" : "; otras fechas")})",
                };
            }

            return _conflictos.Concat(_iguales)
                .Where(o => o.IdFicha > 0)
                .Select(o => Candidato(o, o.PersonaDB, "con ficha", o.NombresTarjetas.Concat(new[] { o.PersonaDB.Nombre, o.PersonaDB.NombreJWHub })))
                .Concat(_personasExistentes
                    .Where(p => !conFicha.Contains(p.Id))
                    .Select(p => Candidato(null, p, "ficha sin tarjeta en este S-21", new[] { p.Nombre, p.NombreJWHub })))
                .OrderByDescending(c => c.Similitud)
                .ThenBy(c => c.Texto, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        // A cada persona nueva, la que puede ser la misma (el nombre igual escrito de otra forma o
        // con una letra distinta, y las fechas encajan): se le pregunta al usuario con «Unir».
        private void BuscarSugerencias()
        {
            foreach (var item in _nuevos)
            {
                item.Sugerencia = Candidatos(item).FirstOrDefault(c => c.PuedeSerLaMisma);
            }
        }

        /// <summary>
        /// Une una persona nueva con otra que ya tiene ficha: sus tarjetas pasan a esa (una sola
        /// ficha, con la actividad de todas). Una ficha sin tarjeta deja de ser una posible baja.
        /// </summary>
        // Los meses con actividad de esas tarjetas: (año de servicio, mes) → lo que tienen.
        private static Dictionary<(string Anio, string Mes), string> MesesDeTarjetas(IEnumerable<PersonaJson> tarjetas)
        {
            var meses = new Dictionary<(string Anio, string Mes), string>();

            foreach (var tarjeta in tarjetas)
            {
                foreach (var informe in tarjeta?.Informe ?? new List<InformeJson>())
                {
                    string firma = DatabaseHelper.FirmaMes(informe.Participacion, informe.Horas, informe.CursosBiblicos, informe.PrecursorAuxiliar, informe.Notas);

                    if (firma.Length > 0)
                    {
                        meses[DatabaseHelper.ClaveMes(tarjeta.AnioServicio, informe.Mes)] = firma;
                    }
                }
            }

            return meses;
        }

        // Los meses con actividad de la otra: los de su ficha y, encima, los de sus tarjetas (al
        // finalizar, las tarjetas se guardan sobre la ficha).
        private static Dictionary<(string Anio, string Mes), string> MesesDe(CandidatoUnion candidato)
        {
            int idFicha = candidato.Item?.IdFicha ?? candidato.Ficha?.Id ?? 0;
            var meses = idFicha > 0 ? DatabaseHelper.ActividadPorMes(idFicha) : new Dictionary<(string Anio, string Mes), string>();

            if (candidato.Item != null)
            {
                foreach (var mes in MesesDeTarjetas(candidato.Item.Tarjetas)) meses[mes.Key] = mes.Value;
            }

            return meses;
        }

        /// <summary>
        /// Los meses en que las dos tienen actividad distinta («octubre (2026)»): al unirlas, en
        /// esos meses se queda la de la otra (con la que se une), y se avisa antes.
        /// </summary>
        public List<string> Solapamiento(SyncItem item, CandidatoUnion candidato) =>
            item == null || candidato == null
                ? new List<string>()
                : DatabaseHelper.Solapados(MesesDeTarjetas(item.Tarjetas), MesesDe(candidato));

        // Antes de unir, si son de distinto sexo o hay meses que las dos tienen distintos, se pregunta.
        private bool ConfirmarUnion(SyncItem item, CandidatoUnion candidato)
        {
            if (candidato.OtroSexo
                && MessageBox.Show(
                    $"«{item.NombreVisual}» y «{candidato.Nombre}» no son del mismo sexo: lo normal es que sean dos personas.\n\nSi las unes, quedará una sola ficha con la actividad de las dos. ¿Unirlas de todos modos?",
                    "Unir", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                return false;
            }

            var solapados = Solapamiento(item, candidato);

            if (solapados.Count == 0) return true;

            return MessageBox.Show(
                $"«{item.NombreVisual}» y «{candidato.Nombre}» tienen actividad distinta en {(solapados.Count == 1 ? "un mes" : solapados.Count + " meses")}:\n\n"
                + string.Join(", ", solapados)
                + $"\n\nEn {(solapados.Count == 1 ? "ese mes" : "esos meses")} se quedará la de «{candidato.Nombre}». El resto de la actividad de las dos se junta.\n\n¿Unirlas?",
                "Unir", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }

        // La actividad de las dos se junta: en los meses que la otra ya tiene, las tarjetas que se
        // unen no escriben nada (ni lo distinto ni un mes vacío, que lo borraría); y un mes vacío
        // de las tarjetas de la otra no borra lo que tienen estas.
        private static void JuntarActividad(SyncItem item, CandidatoUnion candidato)
        {
            var deLaOtra = MesesDe(candidato);
            var deEstas = MesesDeTarjetas(item.Tarjetas);

            foreach (var tarjeta in item.Tarjetas.Where(t => t?.Informe != null))
            {
                tarjeta.Informe.RemoveAll(i => deLaOtra.ContainsKey(DatabaseHelper.ClaveMes(tarjeta.AnioServicio, i.Mes)));
            }

            foreach (var tarjeta in (candidato.Item?.Tarjetas ?? new List<PersonaJson>()).Where(t => t?.Informe != null))
            {
                tarjeta.Informe.RemoveAll(i =>
                    deEstas.ContainsKey(DatabaseHelper.ClaveMes(tarjeta.AnioServicio, i.Mes))
                    && DatabaseHelper.FirmaMes(i.Participacion, i.Horas, i.CursosBiblicos, i.PrecursorAuxiliar, i.Notas).Length == 0);
            }
        }

        public void Unir(SyncItem item, CandidatoUnion candidato)
        {
            if (item == null || candidato == null || !_nuevos.Contains(item)) return;

            JuntarActividad(item, candidato);
            _nuevos.Remove(item);

            if (candidato.Item != null)
            {
                var destino = candidato.Item;
                bool decidida = destino.NombresTarjetas.Any(_fichasDecididas.Contains);

                destino.Tarjetas.AddRange(item.Tarjetas);
                var ordenadas = destino.Tarjetas.OrderByDescending(Anio).ToList();
                destino.Tarjetas.Clear();
                destino.Tarjetas.AddRange(ordenadas);

                AsignarFicha(destino, destino.IdFicha);

                // Si esa ficha ya se decidió aquí, sus datos no se tocan al finalizar: solo la actividad.
                if (decidida)
                {
                    foreach (string nombre in destino.NombresTarjetas) _fichasDecididas.Add(nombre);
                }
            }
            else if (candidato.Ficha != null)
            {
                var ficha = candidato.Ficha;
                _bajas.RemoveAll(b => b.PersonaDB?.Id == ficha.Id);
                item.PersonaDB = ficha;
                item.NombreVisual = ficha.NombreComun;
                AsignarFicha(item, ficha.Id);

                if (HayConflicto(ficha, item.PersonaFakeJSON))
                {
                    item.Descripcion = "Algunos datos del JSON no coinciden con la BD.";
                    _conflictos.Add(item);
                }
                else
                {
                    item.Descripcion = "Ficha idéntica. Se actualizará la actividad en segundo plano.";
                    _iguales.Add(item);
                }
            }

            BuscarSugerencias();
            ActualizarListasUI();
        }

        private void ActualizarListasUI()
        {
            GridConflictos.ItemsSource = null; GridConflictos.ItemsSource = _conflictos;
            GridNuevos.ItemsSource = null; GridNuevos.ItemsSource = _nuevos;
            GridBajas.ItemsSource = null; GridBajas.ItemsSource = _bajas;
            GridIguales.ItemsSource = null; GridIguales.ItemsSource = _iguales;

            TxtNumConflictos.Text = _conflictos.Count.ToString();
            TxtNumNuevos.Text = _nuevos.Count.ToString();
            TxtNumBajas.Text = _bajas.Count.ToString();
            TxtNumIguales.Text = _iguales.Count.ToString();
        }

        // ========================================================
        // MAGIA DE CONVERSIÓN Y COMPARACIÓN
        // ========================================================

        private Persona ConvertirJsonAPersona(PersonaJson json)
        {
            return new Persona
            {
                CongregacionCodigo = _congreCodigo,
                Nombre = json.Nombre,        // Nombre completo oficial del S-21
                NombreJWHub = "",            // El S-21 no confirma que exista un registro en JW Hub
                NombreComun = json.Nombre,   // Por defecto igual, por si es un nuevo publicador
                Sexo = json.Sexo,
                Esperanza = json.Esperanza,
                Nombramiento = json.Nombramiento,
                Servicio = json.Servicio,
                FechaNacimiento = FormatearFechaS21(json.FechaNacimiento),
                FechaBautismo = FormatearFechaS21(json.FechaBautismo),
                Grupo = json.Grupo,            // AÑADIDO: ¡Ahora también importamos el grupo!
                OrigenRegistro = "S21"
            };
        }

        private bool HayConflicto(Persona db, Persona json)
        {
            // NOMBRES: el S-21 es la fuente preferente SOLO para Nombre completo.
            // Nunca usamos el nombre del JSON para sustituir NombreJWHub y tampoco
            // intentamos reemplazar NombreComun, que se prefiere conservar desde JW Hub.
            if (!string.IsNullOrWhiteSpace(json.Nombre))
            {
                string nombreS21 = json.Nombre.Trim();
                if (!string.Equals(db.Nombre?.Trim(), nombreS21, StringComparison.Ordinal)
                    && !SCCosmos.Sincro.NombresPersona.Equivalentes(db.Nombre, nombreS21)) return true;
            }

            // Textos: toda diferencia, incluida solo mayúsculas/minúsculas, es
            // conflicto. Rellenar lo que la ficha no tiene, no: no hay nada que elegir.
            static bool Difiere(string enFicha, string enTarjeta) =>
                !string.IsNullOrEmpty(enTarjeta)
                && !string.IsNullOrWhiteSpace(enFicha)
                && !string.Equals(enFicha, enTarjeta, StringComparison.Ordinal);

            if (Difiere(db.Sexo, json.Sexo)) return true;
            if (Difiere(db.Esperanza, json.Esperanza)) return true;
            if (Difiere(db.Nombramiento, json.Nombramiento)) return true;
            if (Difiere(db.Servicio, json.Servicio)) return true;

            // El nombramiento y el servicio de quien tiene cuenta los da JW Hub: si su
            // ficha no los tiene, una tarjeta no los añade sin preguntar (puede estar mal).
            static bool Anade(string enFicha, string enTarjeta) =>
                string.IsNullOrWhiteSpace(enFicha)
                && !string.IsNullOrWhiteSpace(enTarjeta)
                && !string.Equals(enTarjeta.Trim(), "Publicador", StringComparison.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(db.NombreJWHub)
                && (Anade(db.Nombramiento, json.Nombramiento) || Anade(db.Servicio, json.Servicio))) return true;

            // Fechas
            // La de JW Hub es una aproximación (01/01/año): la exacta del S-21 la sustituye
            // sin preguntar, si el año encaja.
            if (SCCosmos.Sincro.NombresPersona.FechaEnConflicto(db.FechaNacimiento, json.FechaNacimiento)) return true;
            if (SCCosmos.Sincro.NombresPersona.FechaEnConflicto(db.FechaBautismo, json.FechaBautismo)) return true;

            // Grupo (Solo salta conflicto si el JSON dice que pertenece a un grupo > 0 y en la BD no coincide)
            if (json.Grupo > 0 && db.Grupo > 0 && db.Grupo != json.Grupo) return true;

            return false;
        }

        // ========================================================
        // BOTONES DE ACCIÓN (ABREN EL FORMULARIO MÁGICO)
        // ========================================================

        private void MarcarDecidida(SyncItem item, int personaId)
        {
            foreach (string nombre in item.NombresTarjetas.DefaultIfEmpty((item.PersonaFakeJSON?.Nombre ?? "").Trim()))
            {
                _fichaPorTarjeta[nombre] = personaId;
                _fichasDecididas.Add(nombre);
            }
        }

        // Las fichas creadas en esta importación: al cancelar se borran, salvo las que se
        // unieron a una que ya existía (esa se borró al unirlas: ahora es esta).
        private readonly List<(int Id, bool Conservar)> _creadas = new List<(int Id, bool Conservar)>();
        private bool _cancelada;

        private void BtnUnir_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is SyncItem item && item.Sugerencia != null && ConfirmarUnion(item, item.Sugerencia))
            {
                Unir(item, item.Sugerencia);
            }
        }

        private const int SimilitudParaElegirla = 70;

        private void BtnUnirCon_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not SyncItem item) return;

            var candidatos = Candidatos(item);

            if (candidatos.Count == 0)
            {
                MessageBox.Show("Todavía no hay nadie en la base de datos con quien unirla. Si es la misma que otra persona nueva, añade primero a una de las dos.", "Unir", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Elegida de entrada solo si se parece bastante: si no, hay que escogerla.
            var lista = new ListBox { ItemsSource = candidatos, SelectedIndex = candidatos[0].Similitud >= SimilitudParaElegirla ? 0 : -1, Margin = new Thickness(0, 8, 0, 12), MinHeight = 260, ItemTemplate = (DataTemplate)FindResource("CandidatoUnion") };
            ScrollViewer.SetHorizontalScrollBarVisibility(lista, ScrollBarVisibility.Disabled); // un nombre largo, en dos líneas
            var aceptar = new Wpf.Ui.Controls.Button { Content = "Unir", Appearance = Wpf.Ui.Controls.ControlAppearance.Primary, IsDefault = true, Margin = new Thickness(0, 0, 8, 0), MinWidth = 90, IsEnabled = lista.SelectedItem != null };
            lista.SelectionChanged += (_, _) => aceptar.IsEnabled = lista.SelectedItem != null;
            var cancelar = new Wpf.Ui.Controls.Button { Content = "Cancelar", IsCancel = true, MinWidth = 90 };
            var botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            botones.Children.Add(aceptar);
            botones.Children.Add(cancelar);

            var panel = new DockPanel { Margin = new Thickness(16) };
            var titulo = new TextBlock
            {
                Text = $"«{item.NombreVisual}» es la misma persona que:",
                TextWrapping = TextWrapping.Wrap,
                Foreground = (System.Windows.Media.Brush)FindResource("TextFillColorPrimaryBrush"),
            };
            DockPanel.SetDock(titulo, Dock.Top);
            DockPanel.SetDock(botones, Dock.Bottom);
            panel.Children.Add(titulo);
            panel.Children.Add(botones);
            panel.Children.Add(lista);

            var dialogo = new Window
            {
                Title = "Unir con otra persona",
                Owner = this,
                Width = 560,
                Height = 440,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Background,
                Content = panel,
            };

            aceptar.Click += (_, _) => dialogo.DialogResult = lista.SelectedItem != null;
            lista.MouseDoubleClick += (_, _) => dialogo.DialogResult = lista.SelectedItem != null;

            if (dialogo.ShowDialog() == true && lista.SelectedItem is CandidatoUnion elegido && ConfirmarUnion(item, elegido))
            {
                Unir(item, elegido);
            }
        }

        private void BtnResolverConflicto_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is SyncItem item)
            {
                // Resolver un conflicto S-21 no es una fusión con un registro ficticio.
                // Abrimos la persona real y cargamos los valores del JSON como opciones
                // amarillas para escoger campo por campo.
                var ventana = new FormularioPersonaWindow(item.PersonaDB, _personasExistentes);
                ventana.Owner = Window.GetWindow(this);
                ventana.CargarConflictosDesdeJson(item.PersonaFakeJSON);

                if (ventana.ShowDialog() == true)
                {
                    // Llama al motor histórico para clonar la persona si es necesario en lugar de sobrescribirla
                    ventana.PersonaActualizada.OrigenRegistro = DatabaseHelper.CombinarOrigenes(ventana.PersonaActualizada.OrigenRegistro, "S21");
                    DatabaseHelper.ActualizarPersonaDesdeVisitas(ventana.PersonaActualizada);
                    DatabaseHelper.MarcarOrigenPersona(ventana.PersonaActualizada.Id, "S21");
                    MarcarDecidida(item, ventana.PersonaActualizada.Id);

                    // Si se resuelve, lo quitamos de conflictos y lo pasamos a iguales
                    _conflictos.Remove(item);
                    item.Descripcion = "Resuelto manualmente.";
                    _iguales.Add(item);
                    ActualizarListasUI();
                }
            }
        }

        private void BtnAnadirNuevo_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is SyncItem item)
            {
                // Como es nuevo, le pasamos la PersonaJson vacía para que rellene los datos, no fusionamos con nadie
                int nuevoId = DatabaseHelper.InsertarPersonaNueva(item.PersonaFakeJSON);
                item.PersonaFakeJSON.Id = nuevoId;

                var ventana = new FormularioPersonaWindow(item.PersonaFakeJSON, _personasExistentes);
                ventana.Owner = Window.GetWindow(this);
                ventana.ConfigurarOrigenSincronizacion("S21");

                // Unirla con otra persona se hace con «Unir con…» de esta ventana (una sola forma de
                // unir, que conserva la ficha que ya existía).
                ventana.OcultarUnirCon();

                if (ventana.ShowDialog() == true)
                {
                    ventana.PersonaActualizada.OrigenRegistro = DatabaseHelper.CombinarOrigenes(ventana.PersonaActualizada.OrigenRegistro, "S21");
                    DatabaseHelper.ActualizarPersonaDesdeVisitas(ventana.PersonaActualizada);
                    DatabaseHelper.MarcarOrigenPersona(ventana.PersonaActualizada.Id, "S21");
                    MarcarDecidida(item, ventana.PersonaActualizada.Id);
                    _creadas.Add((ventana.PersonaActualizada.Id, ventana.EsUnaFusion()));

                    // Unida a una ficha que ya existía: esa se ha borrado y ahora es esta.
                    if (ventana.IdFusionado > 0)
                    {
                        _personasExistentes.RemoveAll(p => p.Id == ventana.IdFusionado);
                        _bajas.RemoveAll(b => b.PersonaDB?.Id == ventana.IdFusionado);

                        foreach (var otro in _conflictos.Concat(_iguales).Where(o => o.IdFicha == ventana.IdFusionado).ToList())
                        {
                            otro.PersonaDB = ventana.PersonaActualizada;
                            AsignarFicha(otro, ventana.PersonaActualizada.Id);
                        }
                    }

                    _nuevos.Remove(item);
                    item.PersonaDB = ventana.PersonaActualizada;
                    item.Descripcion = "Añadido correctamente.";
                    _iguales.Add(item);
                    BuscarSugerencias();
                    ActualizarListasUI();
                }
                else DatabaseHelper.EliminarPersona(nuevoId); // Rollback si cancela
            }
        }

        private void BtnDarBaja_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is SyncItem item)
            {
                if (MessageBox.Show($"¿Estás seguro de que deseas dar de baja a {item.NombreVisual}?\nNo se borrará su historial, pero dejará de aparecer en las listas actuales.", "Confirmar Baja", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    // SOFT DELETE: Le ponemos la fecha de hoy como eliminación
                    DatabaseHelper.MarcarPersonaEliminada(item.PersonaDB.Id);

                    _bajas.Remove(item);
                    ActualizarListasUI();
                }
            }
        }

        private void BtnRevisarIgual_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is SyncItem item)
            {
                var ventana = new FormularioPersonaWindow(item.PersonaDB);
                ventana.Owner = Window.GetWindow(this);
                ventana.ConfigurarOrigenSincronizacion("S21");
                if (ventana.ShowDialog() == true)
                {
                    ventana.PersonaActualizada.OrigenRegistro = DatabaseHelper.CombinarOrigenes(ventana.PersonaActualizada.OrigenRegistro, "S21");
                    DatabaseHelper.ActualizarPersonaDesdeVisitas(ventana.PersonaActualizada);
                    DatabaseHelper.MarcarOrigenPersona(ventana.PersonaActualizada.Id, "S21");
                    MarcarDecidida(item, ventana.PersonaActualizada.Id);
                }
            }
        }

        private void BtnFinalizar_Click(object sender, RoutedEventArgs e)
        {
            if (_conflictos.Count > 0 || _nuevos.Count > 0)
            {
                if (MessageBox.Show("Aún tienes conflictos o personas nuevas sin revisar. Si continúas, las fichas con conflicto conservarán sus datos (su actividad sí se guarda) y las personas nuevas se añadirán tal como vienen en el S-21.\n\n¿Deseas finalizar de todos modos?", "Atención", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.No)
                {
                    return;
                }
            }

            // Finalizar no pisa lo que ya se ha decidido en esta ventana ni lo que se ha
            // dejado sin revisar: esas fichas conservan sus datos y se guarda su actividad.
            var fichasSinTocar = new HashSet<string>(_fichasDecididas, StringComparer.OrdinalIgnoreCase);
            foreach (var conflicto in _conflictos)
            {
                foreach (string nombre in conflicto.NombresTarjetas) fichasSinTocar.Add(nombre);
            }

            // Las tarjetas de cada persona nueva sin revisar (unidas o con el nombre escrito de otra
            // forma), a una sola ficha: la de su primera tarjeta.
            var tarjetaPrincipal = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var nuevo in _nuevos)
            {
                string principal = nuevo.NombresTarjetas.FirstOrDefault();
                foreach (string nombre in nuevo.NombresTarjetas) tarjetaPrincipal[nombre] = principal;
            }

            // AHORA USA EL CLONADOR MASIVO PARA GUARDAR EL JSON
            DatabaseHelper.GuardarVersionHistoricaJSON(_congreCodigo, _mesReferencia, _listaJson, _fichaPorTarjeta, fichasSinTocar, tarjetaPrincipal);

            // GUARDA LOS TERRITORIOS SI EXISTEN
            if (_listaTerritorios != null) DatabaseHelper.GuardarTerritoriosImportados(_congreCodigo, _listaTerritorios, _mesReferencia);

            MessageBox.Show("Sincronización finalizada correctamente.", "Éxito", MessageBoxButton.OK, MessageBoxImage.Information);

            this.DialogResult = true;
            this.Close();
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e)
        {
            if (!DeshacerCreadas()) return;

            this.DialogResult = false;
            this.Close();
        }

        // Cerrar con la X sin finalizar también es cancelar.
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);

            if (!e.Cancel && DialogResult != true && !DeshacerCreadas())
            {
                e.Cancel = true;
            }
        }

        /// <summary>
        /// Al cancelar, se borran las fichas creadas en esta importación (y lo que tengan), tras
        /// preguntar. Las que se unieron a una ficha que ya existía se conservan: son esa ficha.
        /// False si el usuario prefiere no cancelar.
        /// </summary>
        private bool DeshacerCreadas()
        {
            if (_cancelada) return true;

            var borrar = _creadas.Where(c => !c.Conservar).Select(c => c.Id).Distinct().ToList();
            int conservar = _creadas.Count(c => c.Conservar);

            if (borrar.Count > 0)
            {
                string texto = borrar.Count == 1
                    ? "Se borrará la persona que has añadido en esta importación."
                    : $"Se borrarán las {borrar.Count} personas que has añadido en esta importación.";

                if (conservar > 0)
                {
                    texto += conservar == 1
                        ? "\n\nLa que uniste a una ficha que ya existía se conserva (ahora es esa ficha)."
                        : $"\n\nLas {conservar} que uniste a fichas que ya existían se conservan (ahora son esas fichas).";
                }

                if (MessageBox.Show(texto + "\n\n¿Cancelar la importación?", "Cancelar importación", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    return false;
                }

                foreach (int id in borrar)
                {
                    DatabaseHelper.EliminarPersona(id);
                }
            }

            _creadas.Clear();
            _cancelada = true;
            return true;
        }

        private string FormatearFechaS21(string fecha)
        {
            if (string.IsNullOrWhiteSpace(fecha)) return fecha;

            string valor = fecha.Trim();

            // Solo el mes y el año (la tarjeta no trae el día): así, sin inventarlo.
            var mesYAnio = System.Text.RegularExpressions.Regex.Match(valor, @"^(\d{1,2})[-/](\d{4})$");
            if (mesYAnio.Success && int.Parse(mesYAnio.Groups[1].Value) is >= 1 and <= 12)
                return $"{int.Parse(mesYAnio.Groups[1].Value):00}/{mesYAnio.Groups[2].Value}";

            // Formatos habituales que pueden llegar en los JSON S-21.
            string[] formatos =
            {
                "yyyy-MM-dd", "yyyy/MM/dd",
                "dd/MM/yyyy", "d/M/yyyy", "dd/M/yyyy", "d/MM/yyyy",
                "dd-MM-yyyy", "d-M-yyyy", "dd-M-yyyy", "d-MM-yyyy",
                "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.FFF",
                "yyyy-MM-ddTHH:mm:ssK", "yyyy-MM-ddTHH:mm:ss.FFFK"
            };

            if (DateTime.TryParseExact(valor, formatos, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime fechaExacta))
                return fechaExacta.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

            // Último intento con cultura española, para no perder fechas válidas
            // que incluyan separadores o componentes no contemplados arriba.
            if (DateTime.TryParse(valor, new CultureInfo("es-ES"), DateTimeStyles.AllowWhiteSpaces, out DateTime fechaEs))
                return fechaEs.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

            // Si no puede interpretarse, conservamos el dato original en vez de borrarlo.
            return valor;
        }

        private DateTime? ParsearFechaSegura(string fechaStr)
        {
            if (string.IsNullOrWhiteSpace(fechaStr)) return null;
            if (DateTime.TryParse(fechaStr, out DateTime dt)) return dt;
            return null;
        }

        public class SyncItem
        {
            public Persona PersonaDB { get; set; }
            public Persona PersonaFakeJSON { get; set; }
            public string NombreVisual { get; set; }
            public string Descripcion { get; set; }

            // Las tarjetas de esta persona (una por año de servicio, a veces con el nombre escrito
            // de otra forma), de la más reciente a la más antigua.
            public List<PersonaJson> Tarjetas { get; } = new List<PersonaJson>();

            // La que puede ser la misma persona (se pregunta con «Unir»).
            public CandidatoUnion Sugerencia { get; set; }

            public IEnumerable<string> NombresTarjetas => Tarjetas
                .Select(t => (t?.Nombre ?? "").Trim())
                .Where(n => n.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase);

            public int IdFicha => PersonaDB?.Id ?? 0;

            public Visibility VerUnir => Sugerencia != null ? Visibility.Visible : Visibility.Collapsed;

            // Lo que se ve en la columna de detalles: las tarjetas (si hay varias), el estado y la pregunta.
            public string Detalle
            {
                get
                {
                    var partes = new List<string>();
                    var nombres = NombresTarjetas.ToList();

                    if (Tarjetas.Count > 1)
                    {
                        partes.Add(nombres.Count > 1
                            ? $"{Tarjetas.Count} tarjetas: " + string.Join(" y ", Tarjetas.Select(t => $"«{(t.Nombre ?? "").Trim()}» ({t.AnioServicio})"))
                            : $"{Tarjetas.Count} tarjetas ({string.Join(" y ", Tarjetas.Select(t => t.AnioServicio))})");
                    }

                    if (!string.IsNullOrWhiteSpace(Descripcion)) partes.Add(Descripcion);
                    if (Sugerencia != null) partes.Add($"¿Es la misma persona que «{Sugerencia.Nombre}»?");

                    return string.Join("\n", partes);
                }
            }
        }

        /// <summary>Con quién se puede unir una persona nueva: una fila de la ventana con ficha o una ficha sin tarjeta.</summary>
        public class CandidatoUnion
        {
            public SyncItem Item { get; set; }
            public Persona Ficha { get; set; }
            public string Texto { get; set; }

            /// <summary>De 0 a 100: cuánto se parece el nombre (menos si el sexo o las fechas no encajan).</summary>
            public int Similitud { get; set; }
            public string TextoSimilitud => Similitud + " %";

            /// <summary>El mismo nombre escrito de otra forma o con una letra distinta, y lo demás encaja.</summary>
            public bool PuedeSerLaMisma { get; set; }
            public bool OtroSexo { get; set; }

            public string Nombre => Item?.NombreVisual ?? Ficha?.NombreComun ?? Ficha?.Nombre ?? "";

            public override string ToString() => Texto;
        }
    }
}
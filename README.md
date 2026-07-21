# EPUB Converter & Editor

Herramienta de escritorio para convertir PDFs escaneados o digitales a formato EPUB 3.0, con edición de texto, gestión de capítulos e imágenes, y previsualización antes de exportar.

![Aplicación en uso](Assets/img/aplicacion_en_uso.png)

*Editor en uso: a la izquierda el visor del PDF original, a la derecha el texto extraído y editable. La barra superior muestra el capítulo detectado y el indicador de calidad de extracción.*

---

## Tecnologías

| Componente | Tecnología |
|---|---|
| Framework UI | [Avalonia UI](https://avaloniaui.net/) 12.0.4 (.NET 9) |
| Patrón | MVVM — CommunityToolkit.Mvvm 8.4.0 |
| Lectura de PDF | PdfPig 0.1.9 (texto vectorial) + Docnet.Core (render de páginas) |
| Serialización | System.Text.Json |
| Empaquetado EPUB | ZIP manual (System.IO.Compression) — EPUB 3.0 |

---

## Requisitos

- .NET 9 SDK
- Windows 10/11 (probado en Windows 11)

---

## Ejecución

Desde la carpeta del proyecto:

```bash
dotnet run --project EpubConverter.csproj
```

Para publicar como ejecutable independiente:

```bash
dotnet publish EpubConverter.csproj -c Release -r win-x64 --self-contained
```

### Notas de compilación

El proyecto compila sin errores. Genera dos tipos de advertencia, ambas inofensivas:

- **`NU1603`** — el `.csproj` declara `Docnet.Core 2.4.0`, versión que ya no está publicada en NuGet, por lo que se resuelve **2.6.0**. Para eliminar la advertencia, actualiza la versión en el `.csproj`.
- **`AVLN3001`** — afecta a las ventanas de diálogo porque usan constructores con parámetros. No supone problema: todas se instancian desde código, no mediante el cargador XAML en tiempo de ejecución.

---

## Estructura del proyecto

```
EpubConverter/
├── Assets/
│   ├── img/
│   │   ├── icono.png              # Icono de la aplicación
│   │   └── *.png                  # Capturas de pantalla
│   └── AppTheme.axaml             # Paleta de colores y estilos globales
│
├── Core/
│   ├── Models/
│   │   └── ProjectState.cs        # Modelos de datos del proyecto
│   └── Services/
│       ├── EpubBuilderService.cs  # Genera el archivo .epub
│       ├── FileLoaderService.cs   # Carga PDF, caché de páginas, detección de capítulos
│       ├── PdfExtractorService.cs # Extracción de texto e imágenes del PDF
│       └── ProjectManagerService.cs # Guarda/carga proyectos .epubproj (ZIP + JSON)
│
├── ViewModels/
│   ├── MainWindowViewModel.cs     # Navegación entre vistas (Welcome ↔ Workspace)
│   ├── WorkspaceViewModel.cs      # Lógica principal: páginas, edición, zoom, conversión
│   └── WelcomeViewModel.cs        # Pantalla de inicio
│
├── Views/
│   ├── MainWindow.axaml           # Ventana principal (contenedor)
│   ├── WorkspaceView.axaml        # Vista del editor (6 pestañas)
│   ├── WorkspaceView.axaml.cs     # Code-behind: selección de texto, diálogos
│   ├── WelcomeView.axaml          # Pantalla de bienvenida
│   ├── ImagePreviewWindow.axaml   # Previsualización de imágenes con zoom
│   ├── ImagePickerDialog.axaml    # Selector de imagen para insertar en el texto
│   ├── EpubPreviewWindow.axaml    # Previsualización del EPUB antes de convertir
│   └── TextInputDialog.axaml      # Diálogo de entrada de texto (renombrar capítulo)
│
├── App.axaml / App.axaml.cs       # Bootstrap de Avalonia + captura de excepciones
├── Program.cs                     # Entry point + captura de errores no manejados
├── .gitignore
└── EpubConverter.csproj
```

---

## Formato de proyecto `.epubproj`

Un `.epubproj` es un archivo ZIP que contiene:

```
project.json      — metadatos, textos editados, capítulos, imágenes
pdf/document.pdf  — copia embebida del PDF original
```

Esto permite mover el proyecto sin perder el PDF de referencia.

---

## Flujo de trabajo

### 1. Crear o abrir proyecto

![Pantalla de inicio](Assets/img/pantalla_inicio.png)

- **Nuevo**: introduce título y volumen → selecciona un PDF → la app extrae texto y detecta capítulos automáticamente.
- **Abrir**: selecciona un `.epubproj` existente.

Al cargar un PDF, la aplicación analiza todas las páginas: extrae el texto vectorial, detecta imágenes y aplica las estrategias de detección de capítulos.

![Carga del proyecto](Assets/img/carga_proyecto.png)

### 2. Visor de PDF

El panel izquierdo muestra la página original del PDF y tiene **ancho fijo**, de modo que no cambia de tamaño al redimensionar la ventana.

| Control | Función |
|---|---|
| `◀` / `▶` | Página anterior / siguiente |
| `−` / `+` | Alejar / acercar (25 % – 300 %) |
| `⊙` | Restablecer zoom al 100 % |

El zoom **re-renderiza la página a mayor resolución** en lugar de escalar píxeles, por lo que el texto pequeño se mantiene nítido y legible. Al ampliar más allá del área visible aparecen barras de desplazamiento que permiten recorrer la hoja en las cuatro direcciones (arriba, abajo, izquierda y derecha).

### 3. Pestaña Editor

Navegación página por página. Para cada página:

- El texto extraído aparece en el editor a la derecha.
- Las páginas escaneadas (sin texto vectorial) muestran un banner de aviso; el texto de OCR puede editarse igual.
- Botones de limpieza: **Espacios** (elimina espacios dobles), **Vacías** (líneas en blanco sobrantes), **Saltos** (une palabras cortadas por guion).
- Marcado semántico: `<b>texto</b>`, `<i>texto</i>`, `<note>texto</note>` → se convierten a `<strong>`, `<em>`, `<aside>` en el EPUB.
  - Selecciona el texto y pulsa **B Negrita** / **I Cursiva** / **Nota**.
- **Original**: restaura el texto extraído originalmente, descartando las ediciones de esa página.
- **Marcar como inicio de capítulo**: crea un capítulo en la pestaña Capítulos a partir de la página actual.
- El indicador de calidad (barra verde/amarilla/roja) muestra qué tan similar es el texto editado al original.

#### Insertar una imagen en un punto concreto del texto

El botón **Imagen** permite decidir en qué punto exacto del texto aparecerá cada ilustración:

1. Coloca el cursor en el lugar del texto donde quieras la imagen.
2. Pulsa **Imagen** y elige una de la lista.
3. Se inserta un marcador `<img:id>` en su propia línea.

Al convertir, ese marcador se sustituye por la imagen **en esa posición exacta** del capítulo. Las imágenes que no se coloquen manualmente se siguen añadiendo al final de su capítulo, como antes.

> Si el marcador apunta a una imagen que se eliminó después, simplemente se omite: no genera error ni texto suelto en el EPUB.

### 4. Pestaña Capítulos

Lista de capítulos detectados automáticamente o añadidos manualmente.

- **Re-detectar**: vuelve a analizar el PDF con las estrategias seleccionadas en la pestaña **Detect**.
- Estrategias disponibles: líneas en MAYÚSCULAS, palabras clave, numeración, tamaño de fuente, símbolos decorativos, líneas cortas aisladas, sin puntuación final.
- Los capítulos se pueden reordenar (`▲` `▼`), renombrar y eliminar individualmente o en grupo.

### 5. Pestaña Imágenes

Lista de imágenes detectadas en el PDF, ordenadas por página.

- **Ver**: abre la previsualización con zoom.
- **Usar portada**: renderiza la página seleccionada como PNG y la asigna como portada del EPUB.
- **+ Externa**: agrega una imagen de disco (PNG, JPG, WEBP, GIF) al proyecto.

Cualquier imagen de esta lista —detectada o externa— puede colocarse en un punto concreto del texto con el botón **Imagen** del editor.

### 6. Pestaña Texto

Muestra todo el texto del libro en una sola vista (solo lectura). Permite buscar y marcar fragmentos como inicio de capítulo.

### 7. Pestaña Meta

Título, autor, volumen, idioma, ISBN, descripción y portada del EPUB.
Pulsa **Guardar metadatos** para que se incluyan en la conversión.

### 8. Conversión a EPUB

Pulsa **Convertir a EPUB** en la barra inferior.

1. Aparece una ventana de previsualización con portada, lista de capítulos e imágenes por capítulo.
2. Si confirmas, se genera el `.epub` en la misma carpeta que el `.epubproj`.

El EPUB resultante es EPUB 3.0 válido con:

- Tabla de contenidos (NCX + NAV)
- Hoja de estilos CSS interna
- Imágenes embebidas, en la posición elegida dentro del texto o al final de su capítulo
- Marcado semántico (`<strong>`, `<em>`, `<aside>`)
- Imagen de portada declarada en el OPF

---

## Guardar el proyecto

| Botón | Comportamiento |
|---|---|
| **Guardar** | Si el proyecto ya tiene ruta, sobreescribe el `.epubproj`. Si es nuevo, abre diálogo "Guardar como". |
| **Guardar como…** | Siempre abre diálogo para elegir nueva ubicación. |

Los textos editados, capítulos, imágenes y metadatos se guardan en el proyecto. El PDF original se embebe en el `.epubproj`.

---

## Decisiones técnicas

### ¿Por qué Avalonia?

Avalonia es un framework de UI multiplataforma para .NET con interfaz declarativa en XAML. A diferencia de otros, **no envuelve los controles nativos del sistema**: los dibuja con Skia, por lo que la apariencia es idéntica en todos los sistemas y la paleta personalizada se respeta con exactitud.

Encaja en este proyecto porque:

- **Interoperabilidad nativa directa.** Docnet.Core rasteriza PDF mediante código nativo y PdfPig extrae el texto; en .NET se invocan en proceso, sin puentes.
- **Alternativa viva a WPF.** WPF ofrece el mismo modelo de XAML/MVVM pero es exclusivo de Windows y está en mantenimiento. Avalonia conserva ese modelo y mantiene abierta la puerta a Linux y macOS.
- **WinForms** carece de data binding y estilos modernos; **MAUI** está orientado a móvil y no soporta Linux en escritorio.
- **Electron** implicaría empaquetar Chromium para una herramienta de procesamiento local de archivos.

Contrapartidas a tener en cuenta: al no usar controles nativos, la aplicación no se siente 100 % nativa en cada sistema y el soporte de accesibilidad es más limitado que en WPF; además el ecosistema de componentes de terceros es más pequeño.

### Bindings compilados

El `.csproj` activa `AvaloniaUseCompiledBindingsByDefault`, por lo que **los bindings se validan al compilar**. Un binding a una propiedad o comando inexistente rompe la compilación en lugar de fallar en silencio al abrir la vista.

---

## Paleta de colores

| Variable | Color | Uso |
|---|---|---|
| `BrBG` | `#000002` | Fondo principal |
| `BrFG` | `#1a1a2e` | Paneles / tarjetas |
| `BrAccent` | `#fdb360` | Botones primarios, resaltados |
| `BrText` | `#e8eaf0` | Texto principal |
| `BrSecondary` | `#7a8090` | Texto secundario |
| `BrSuccess` | `#3fb950` | Indicadores OK |
| `BrWarning` | `#d29922` | Páginas escaneadas |
| `BrError` | `#f85149` | Errores |

---

## Archivos de log

Si la app cierra inesperadamente, revisa:

```
crash.log   (junto al ejecutable o en la carpeta de salida)
```

Captura excepciones del UI thread y tareas no observadas.

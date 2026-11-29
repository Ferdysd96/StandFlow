# Multilenguaje (i18n) de StandFlow — Diseño

Fecha: 2026-11-29

## Objetivo

La aplicación se muestra en el idioma de Windows del usuario. Si ese idioma no está soportado, se muestra en inglés. El usuario puede fijar el idioma manualmente en Ajustes.

Idiomas soportados: inglés (`en`), alemán (`de`), español (`es`), francés (`fr`) y portugués de Brasil (`pt-BR`).

Fuera de alcance: cambio de idioma en caliente (se aplica al reiniciar) e idiomas adicionales.

## Estado actual

- Los textos de la interfaz están en `StandFlow.Desktop/Resources/Strings.resx` (~284 claves, español neutro). Se acceden con `Strings.cs`.
- Los textos de notificaciones están en `StandFlow.Application/Resources/Messages.resx` (~23 claves, español neutro). Se acceden con `Messages.cs`.
- Ambos accesores llaman a `ResourceManager.GetString(name, CultureInfo.InvariantCulture)`, por lo que nunca se elige un idioma.
- Los nombres de los perfiles predefinidos están sembrados en la base de datos en español ("Principiante", "Equilibrado", "Moderado", "Personalizado").
- Motivos, estados y tipos de actividad son enums que ya se traducen en la capa de interfaz.

## Diseño

### 1. Recursos

- `Strings.resx` y `Messages.resx` (neutros) pasan a **inglés**. El fallback estándar de .NET resuelve así cualquier cultura no soportada a inglés.
- El español actual se mueve a `Strings.es.resx` y `Messages.es.resx`.
- Se añaden `*.de.resx`, `*.fr.resx` y `*.pt-BR.resx` para ambos recursos.
- Las traducciones conservan los placeholders `{n}` y el tono actual.
- `Strings.Get` y `Messages.Get` pasan a usar `CultureInfo.CurrentUICulture`. El `ResourceManager` aplica el fallback.
- Los ensamblados satélite se generan por el SDK (no requiere configuración adicional). Hay que comprobar que las publicaciones portable e instalador (`.iss`) los incluyan.

### 2. LocalizationService (Application)

Clase en `StandFlow.Application` con lógica pura y testeable:

- `string Resolve(string setting, CultureInfo osUiCulture)` devuelve el código de idioma efectivo:
  - Si `setting` es uno de los 5 códigos soportados, lo devuelve.
  - Si `setting` es vacío o inválido (automático), mapea `osUiCulture.TwoLetterISOLanguageName`: `en`, `de`, `es`, `fr` y `pt` (cualquier `pt-*` da `pt-BR`).
  - Cualquier otro valor da `en`.
- `Apply(string code)` en `StandFlow.Desktop` fija `CultureInfo.DefaultThreadCurrentUICulture`, `DefaultThreadCurrentCulture`, `CurrentUICulture` y `CurrentCulture`. Así cambian también los formatos de fecha, hora y número.
- Se invoca al arrancar, tras leer los ajustes de la base de datos y antes de crear la ventana principal y el icono de la bandeja.
- Si falla la lectura de ajustes, usa `Resolve("", ...)`.

### 3. Ajuste de usuario

- Nuevo campo `Language` (string, máx. 10, por defecto `""`) en `UserSettings`, con migración EF.
- Valores válidos: `""`, `en`, `de`, `es`, `fr`, `pt-BR`. `SettingsService` normaliza cualquier otro valor a `""`.
- `SettingsViewModel` y `SettingsPage` añaden un `ComboBox` en la sección Apariencia, junto al tema:
  - Automático (idioma de Windows), English, Deutsch, Español, Français, Português (Brasil).
  - Los nombres de idioma se muestran en su propio idioma y no se traducen.
- Al guardar un idioma distinto del activo, se muestra un aviso de que se aplica al reiniciar, con un botón para reiniciar la aplicación ahora.

### 4. Casos especiales

- **Perfiles predefinidos:** no se modifica la base de datos ni las migraciones existentes. Los perfiles con los IDs sembrados (`a1b2c3d4-0001..0004`) muestran el nombre traducido por ID, con claves `ProfileNameBeginner`, `ProfileNameBalanced`, `ProfileNameModerate` y `ProfileNameCustom`. Los perfiles creados por el usuario conservan su nombre. Si el usuario renombra un perfil sembrado, se respeta el nombre editado. Para esto, la traducción solo se aplica si el nombre guardado coincide con el nombre sembrado original en español.
- **Exportación CSV:** los encabezados salen en el idioma activo. Se verifica que el separador y el formato numérico sigan produciendo un CSV válido para cada cultura.
- **Textos escritos a mano:** se revisan los XAML, el menú de la bandeja y los view models. Cualquier texto fijo se pasa a recursos.
- **Registros (Serilog):** se mantienen en español, ya que no son visibles para el usuario.

### 5. Pruebas

- `LocalizationServiceTests`:
  - Automático con cada cultura soportada.
  - Cultura no soportada (por ejemplo `ja-JP`) da `en`.
  - `pt-PT` da `pt-BR`.
  - Ajuste manual prevalece sobre la cultura del sistema.
  - `Resolve` con un valor manual inválido lo trata como automático.
- `ResourceParityTests`: para cada `.resx` de cada idioma, verifica que tenga exactamente las mismas claves que el neutro y los mismos placeholders `{n}`.
- Prueba de `SettingsService` para persistir y normalizar `Language`.
- Prueba del traductor de nombres de perfil predefinido.

## Riesgos

- Calidad de las traducciones al alemán, francés y portugués: son generadas y conviene que las revise un hablante nativo.
- Longitud de los textos en alemán y francés: puede desbordar botones o etiquetas. Se verifica visualmente en la interfaz.

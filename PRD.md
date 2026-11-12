# PRD-002: Armador de Base de Conocimiento (MVP) — herramienta mínima para que un restaurador cargue su criterio de identificación de procesos fotográficos y mida si alcanza

## Contexto y Problema

El museo tiene un acervo fotográfico numeroso por inventariar. Para cada obra hay que determinar el
**proceso fotográfico** con que fue hecha, porque de eso dependen su datación, su valoración y
—sobre todo— cómo se la conserva y se la manipula.

El restaurador hace ese trabajo con su experiencia y con el *Graphics Atlas* del Image Permanence
Institute (IPI/RIT), que usa como referencia autorizada. El Atlas describe 42 procesos y publica
los datos de 219 especímenes caracterizados en once facetas (tipo de objeto, formato, época,
asunto, soporte, color/tono, deterioro, brillo, textura, estructura de imagen y estructura de
capas).

El problema no es que falte información, sino que **no está en forma de decisión**. Los datos del
Atlas dicen qué valores se observaron en cada espécimen, pero no distinguen lo típico de lo
posible y **nunca dicen qué excluye a un proceso**. Además están desbalanceados: un proceso tiene
31 especímenes y otro tiene 1. Saber en qué fijarse, qué característica es decisiva y cuál solo
compatible, y qué descarta un proceso es conocimiento tácito del restaurador, y ninguna aplicación
lo adivina.

Este producto existe para que el restaurador vuelque ese criterio en una base de conocimiento, y
para responder lo antes posible una pregunta: **¿alcanza el esquema, cargado por él, para
reproducir sus propios dictámenes?** Cargar conocimiento sin evidencia de que el esquema alcanza
para decidir es el modo clásico en que fracasan los sistemas basados en conocimiento. Por eso la
herramienta incluye su propio instrumento de medición: un conjunto de control de obras ya
dictaminadas contra el que la base se puede ejecutar en cualquier momento de la carga.

Solo se construye la base de conocimiento. Ninguna aplicación la consume todavía.

### Usuario

**Quién.** Un restaurador del museo. Experto en su dominio; no programador. No tiene permisos de
administrador en su máquina ni acceso a infraestructura del museo.

**Qué necesita.** Cargar conocimiento en ratos sueltos entre otras tareas, poder cerrar la
aplicación en cualquier momento sin perder nada, y retomar sabiendo dónde había quedado. Partir
de lo que ya trae el Atlas en lugar de una pantalla en blanco, y ver si lo que cargó reproduce
sus dictámenes, y por qué no cuando no lo hace.

---

## Objetivos

- **Validar el esquema**: saber, con el conjunto de control, si las afirmaciones típico / posible /
  excluyente sobre las once facetas reproducen los dictámenes del restaurador (AC-04).
- **Que la base sea suya**: sus criterios de discriminación, no un volcado del Atlas.
- **Que sea trazable**: cada afirmación con su fuente.
- **Que el restaurador pueda iterar**: corregir la base a partir de lo que muestre cada ejecución
  del conjunto de control.

---

## Requerimientos Funcionales

### Ingesta

- **RF-01** — El sistema debe descubrir el catálogo de procesos desde `/identification/`, obteniendo
  nombre y `process_id` de cada uno, sin lista embebida en el código.
- **RF-02** — El sistema debe, para cada proceso, resolver vía `/change_process_idpage/` el nombre
  de su grupo y sus especímenes con id y nombre.
- **RF-03** — El sistema debe descargar la matriz completa de vectores de característica desde
  `/json_process_keyword_list/`.
- **RF-04** — El sistema debe registrar cada ingesta como una **instantánea identificada**: fecha,
  URL y hash de cada recurso descargado. Todo dato importado debe poder remitirse a la instantánea
  de la que salió.

### Normalización

- **RF-05** — El sistema debe parsear los vectores de característica de forma robusta frente a la
  suciedad comprobada en la matriz: comas dentro de los valores, comas URL-encodeadas y espacios
  sobrantes alrededor de los separadores. El parseo no debe perder ni inventar valores, y no
  corrige capitalización, espacios internos ni typos: esas variantes las resuelve RF-06.
- **RF-06** — El sistema debe detectar las variantes de un mismo valor dentro de la matriz JSON
  (p. ej. `Brwon`, `black` / `Black`, `Applied Color` / `Applied color`) y presentárselas al
  restaurador para que elija el término canónico, quedando las demás registradas como alias.
  Dos valores de la misma faceta se proponen como variantes si coinciden ignorando mayúsculas y
  espacios, o si difieren en hasta 2 caracteres. Nada se fusiona sin la elección del
  restaurador; si rechaza la propuesta, quedan como valores distintos. Para cada término
  canónico, el restaurador puede cargar de forma opcional su término en español.

### Curaduría

- **RF-07** — El sistema debe definir las facetas en dos niveles: **observaciones** (color/tono,
  deterioro, brillo, estructura de imagen, estructura de capas), que se miran en la obra, y
  **contexto** (tipo de objeto, formato, época, asunto, soporte, textura de superficie), que
  acotan el universo antes de recurrir al instrumental.
- **RF-08** — El sistema debe proponer, para cada proceso, un **borrador** del rango de cada
  faceta, agregando los vectores de sus especímenes, e indicar cuántos especímenes lo sustentan.
- **RF-09** — El sistema debe permitir clasificar cada par proceso-valor como **típico** (lo que se
  espera del proceso), **posible** (ocurre, pero no es característico), **excluyente** (es
  incompatible con el proceso y lo descarta) o **sin datos** (no determinado), partiendo del
  borrador y sin obligar a recorrerlo entero de una vez.
- **RF-10** — El sistema debe exigir fuente en toda afirmación: URL del Atlas con su instantánea, o
  "criterio del restaurador" con justificación opcional. No se puede guardar una afirmación sin
  fuente.
- **RF-11** — El sistema debe mostrar por proceso su cobertura — cantidad de especímenes,
  afirmaciones cargadas, facetas sin datos — como señal explícita de confianza.
- **RF-12** — El sistema debe permitir marcar qué procesos están presentes en el acervo del museo,
  para poder priorizar la carga.

### Validación

- **RF-13** — El sistema debe permitir cargar un **conjunto de control**: obras que el restaurador
  ya dictaminó, cada una con sus observaciones por faceta y el proceso que él determinó. La carga
  es por formulario, obra por obra, eligiendo los valores de cada faceta del vocabulario
  canónico.
- **RF-14** — El sistema debe ejecutar el conjunto de control contra la base y reportar, obra por
  obra, uno de tres resultados, según esta regla:
  1. **Descarte.** Un proceso queda descartado si alguno de los valores observados en la obra es
     **excluyente** para él, en cualquier faceta (observación o contexto). Solo lo excluyente
     descarta: un valor típico, posible o sin datos no descarta. Una faceta no observada en la
     obra no interviene.
  2. **Orden.** Los procesos no descartados se ordenan por la cantidad de valores observados en
     la obra que la base registra como **típicos** de ese proceso y, a igualdad, por la cantidad
     de **posibles**. Todas las facetas cuentan por igual.
  3. **Resultado**, respecto del proceso que dictaminó el restaurador:
     - **mismo proceso**: queda primero en el orden y ningún otro empata con él;
     - **candidatos que lo contienen**: no fue descartado, pero no queda primero o empata;
     - **incompatible**: fue descartado, incluido el caso en que no queda ningún candidato.
- **RF-15** — El sistema debe explicar cada resultado: qué observación descartó qué procesos y qué
  afirmación lo sustenta, y, para cada candidato no descartado, qué valores observados
  coincidieron como típicos y cuáles como posibles. Un resultado sin explicación no sirve para
  corregir la base.

### Atribución

- **RF-16** — El sistema debe mostrar en la aplicación la atribución y el aviso de copyright de
  IPI/RIT, y la URL de la fuente.

---

## Requerimientos No Funcionales

- **RNF-01** — Ejecutable portable: se abre con doble clic, sin instalación y sin permisos de
  administrador. Desde el doble clic hasta poder trabajar: **< 5 s**.
- **RNF-02** — Sin servidor ni motor de base de datos externo. Nada que el área de sistemas tenga
  que aprovisionar.
- **RNF-03** — Operación completa sin red una vez hecha la ingesta.
- **RNF-04** — Todos los datos en almacenamiento local, respaldables copiando una carpeta y
  restaurables copiándola de vuelta.
- **RNF-05** — Trabajo incremental y durable: un cierre abrupto pierde **0 afirmaciones
  guardadas**; solo puede perderse la edición en curso, y al reabrir se puede retomar donde se
  dejó.
- **RNF-06** — Sin telemetría ni envío de datos a terceros. El único tráfico de salida es la
  descarga del catálogo y de la matriz durante la ingesta.
- **RNF-07** — Interfaz en español. Cada valor del vocabulario se muestra con su término en
  inglés tal como lo usa el Atlas y, si el restaurador lo cargó (RF-06), con su término en
  español. La herramienta no traduce valores por su cuenta.
- **RNF-08** — Buscar un proceso, abrir su ficha y guardar una afirmación responden en
  **< 500 ms p95**. La ingesta debe informar progreso y poder reanudarse, y hace los pedidos al
  Atlas de a uno, con al menos **1 s** entre pedidos, para no cargar el sitio.

---

## Criterios de Aceptación

- **AC-01 (RF-01–RF-04):** Dado un armador sin ninguna instantánea cargada y con acceso a la red
  (D-02), cuando el restaurador inicia la ingesta, entonces la completa por sí solo, sin
  asistencia técnica, y queda registrada una instantánea identificada con fecha, URL y hash de
  cada recurso descargado.
- **AC-02 (RF-10):** Dado una afirmación sin fuente, cuando el restaurador intenta guardarla,
  entonces el sistema no la guarda; en consecuencia, la base tiene **0 afirmaciones sin fuente**.
- **AC-03 (RF-05, RF-06):** Dado la matriz JSON con la suciedad descrita en RF-05 y sus variantes
  ya resueltas por el restaurador, cuando abre el borrador de cualquier proceso, entonces cada
  valor aparece una sola vez, con su término canónico, y quedan **0 variantes sin mapear**.
- **AC-04 (RF-13, RF-14):** (medición del MVP) Dado un conjunto de control de al menos **20
  obras**, con al menos una obra de cada proceso marcado como presente en el acervo (RF-12), y el
  umbral que el restaurador acordó al empezar (D-04; **80 %** si no fijó otro), cuando se ejecuta
  el conjunto de control contra la base, entonces hay **0 resultados incompatibles** y el
  resultado es **mismo proceso** (RF-14) en al menos ese porcentaje de obras.
  *No cumplirlo no es un fallo del software: señala que falta conocimiento o que el esquema no
  alcanza. Es la pregunta que este MVP existe para responder. La corrección del software la
  verifica AC-18.*
- **AC-05 (RNF-05):** Dado afirmaciones guardadas durante la curaduría, cuando se corta la
  energía, entonces al reabrir se conservan todas (**0 afirmaciones guardadas perdidas**) y se
  puede retomar donde se dejó.
- **AC-06 (RF-07):** Dado una instantánea ingestada, cuando el restaurador abre la ficha de un
  proceso, entonces las facetas aparecen separadas en observaciones (color/tono, deterioro,
  brillo, estructura de imagen, estructura de capas) y contexto (tipo de objeto, formato, época,
  asunto, soporte, textura de superficie).
- **AC-07 (RF-08):** Dado un proceso con especímenes en la matriz, cuando se abre su ficha,
  entonces cada faceta muestra como borrador la unión de los valores de sus especímenes y la
  cantidad de especímenes que lo sustentan (p. ej. 31 en Silver Gelatin, 1 en Bromoil).
- **AC-08 (RF-09):** Dado un borrador, cuando el restaurador clasifica solo parte de los pares y
  cierra la aplicación, entonces al reabrir los pares clasificados conservan su estado y los
  demás figuran como sin datos.
- **AC-09 (RF-11):** Dado un proceso con afirmaciones cargadas en parte, cuando se muestra su
  cobertura, entonces la cantidad de especímenes, de afirmaciones cargadas y de facetas sin
  datos coinciden con lo que hay en la base.
- **AC-10 (RF-12):** Dado procesos marcados como presentes en el acervo, cuando el restaurador
  lista los procesos, entonces puede ver primero, o solo, los del acervo.
- **AC-11 (RF-16):** Dado la aplicación abierta, cuando el restaurador busca la atribución,
  entonces el aviso de copyright de IPI/RIT y la URL de la fuente son accesibles desde la
  pantalla principal.
- **AC-12 (RNF-01):** Dado el `.exe` copiado en una carpeta de la máquina del restaurador, sin
  permisos de administrador y con la base completa (ver AC-16), cuando hace doble clic, entonces
  la aplicación abre sin pedir instalación ni elevación y puede trabajar en **< 5 s**.
- **AC-13 (RNF-03):** Dado una instantánea ya ingestada, cuando se desconecta la red, entonces
  todas las funciones salvo la ingesta siguen disponibles.
- **AC-14 (RNF-04):** Dado una base con afirmaciones, cuando se copia la carpeta de datos a otra
  ubicación o máquina y se abre el `.exe` desde ahí, entonces están todos los datos.
- **AC-15 (RNF-06):** Dado la aplicación en uso fuera de la ingesta, cuando se monitorea el
  tráfico de red, entonces hay **0 conexiones salientes**.
- **AC-16 (RNF-08):** Dado una base completa (todos los pares proceso-valor de los 42 procesos
  clasificados y un conjunto de control cargado), cuando el restaurador busca un proceso, abre
  su ficha o guarda una afirmación, en la máquina del restaurador, entonces cada operación
  responde en **< 500 ms p95**.
- **AC-17 (RNF-08):** Dado una ingesta interrumpida, cuando el restaurador la vuelve a iniciar,
  entonces informa el progreso y retoma desde donde quedó, sin volver a descargar los recursos
  ya obtenidos.
- **AC-18 (RF-14):** Dado una base y un conjunto de control de prueba con el resultado y el orden
  esperados de cada obra calculados a mano según la regla de RF-14, que cubren al menos: descarte
  por un excluyente de observación y por uno de contexto, una obra con varios valores en una
  faceta, una faceta no observada, un valor sin datos, un desempate por posibles, un empate en
  el primer lugar y una obra sin ningún candidato, cuando se ejecuta el conjunto de control,
  entonces cada obra obtiene exactamente el resultado y el orden esperados.
- **AC-19 (RF-15):** Dado el conjunto de control de prueba de AC-18, cuando se ejecuta, entonces la
  explicación de cada obra cita, para cada proceso descartado, la afirmación excluyente que lo
  descartó junto con su fuente (RF-10), y para cada candidato no descartado, los valores
  observados que coincidieron como típicos y como posibles; no hay **ningún proceso descartado
  sin afirmación citada**.
- **AC-20 (RF-13):** Dado el vocabulario canónico resuelto, cuando el restaurador carga una obra
  con valores en algunas facetas (y más de uno en alguna) y el proceso que dictaminó, y cierra y
  reabre la aplicación, entonces la obra conserva sus valores y su proceso. No se puede guardar
  una obra sin proceso dictaminado, sin ningún valor observado o con un valor fuera del
  vocabulario canónico.
- **AC-21 (RF-06):** Dado una matriz con `Brown` y `Brwon`, `black` y `Black`, y `Applied Color` y
  `Applied color` en la misma faceta, cuando se ejecuta la detección de variantes, entonces cada
  par aparece como propuesta y ningún valor se fusiona hasta que el restaurador elige el término
  canónico. Si rechaza la propuesta `Brown` / `Brwon`, ambos figuran como valores distintos en el
  borrador.
- **AC-22 (RF-08, RF-09):** Dado una instantánea recién ingestada y ninguna afirmación cargada,
  cuando se abre el borrador de cualquier proceso, entonces hay **0 pares excluyentes**,
  incluidos los valores que ningún espécimen del proceso tiene. Un par solo pasa a excluyente
  cuando el restaurador lo clasifica así.
- **AC-23 (RNF-08):** Dado una ingesta en curso, cuando se registran los pedidos que hace al
  Atlas, entonces nunca hay dos pedidos simultáneos ni dos pedidos separados por **menos de
  1 s**.
- **AC-24 (RNF-02):** Dado una máquina con Windows 11 sin el runtime de .NET ni ningún motor de
  base de datos instalados, cuando el restaurador abre el ejecutable, entonces todas las
  funciones están disponibles y no corre ningún servicio ni proceso aparte del propio
  ejecutable.
- **AC-25 (RNF-07, RF-06):** Dado un término canónico con término en español cargado y otro sin
  él, cuando el restaurador recorre las pantallas, entonces todos los textos de la interfaz
  están en español, el primer valor se muestra con su término en español y en inglés, y el
  segundo solo en inglés, tal como figura en el Atlas.

---

## Prioridad de Entrega

No saca nada del alcance: indica qué terminar primero si el plazo no alcanza para todo. Los RNF
de durabilidad, portabilidad y red (RNF-01 a RNF-07) valen desde la primera tanda.

1. **Base cargable**: ingesta con ritmo limitado, parseo, variantes, curaduría y atribución
   (RF-01 a RF-10, RF-16; AC-01 a AC-03, AC-05 a AC-08, AC-11, AC-21 a AC-23).
2. **Medición**: conjunto de control, regla de decisión y explicaciones (RF-13 a RF-15; AC-04,
   AC-18 a AC-20). Es la pregunta que el MVP existe para responder: si el plazo aprieta, esta
   tanda va antes que la tercera.
3. **Apoyo a la carga**: cobertura, acervo, ingesta reanudable y rendimiento (RF-11, RF-12,
   RNF-08; AC-09, AC-10, AC-16, AC-17).

---

## Fuera de Alcance

- **Identificar obras.** La herramienta no recibe fotografías del acervo ni emite dictámenes sobre
  ellas. La única excepción es el conjunto de control, donde las obras entran como instrumento de
  medición de la base, no como trabajo de inventario.
- **Una aplicación que consuma la base**, y con ella la publicación y el versionado de un paquete
  exportable. El respaldo lo cubre RNF-04.
- **Integración con el inventario del museo.**
- **Análisis automático de imágenes.** Ningún modelo de visión propone candidatos a partir de una
  foto.
- **Trabajo colaborativo**: un solo restaurador, una sola máquina. Sin varios autores, revisión por
  pares, edición concurrente ni control de acceso.
- **Que la herramienta modifique el Atlas o interactúe con IPI.** La relación con la fuente es de
  lectura, en un sentido, y por instantáneas.
- **Contenido del Atlas más allá del catálogo y la matriz**: la prosa de las fichas de proceso
  (fechas de uso, nombres alternativos, características clave, `What to look for`), las guías
  visuales en PDF y sus láminas de referencia, y las imágenes de ejemplo.
- **Fuentes distintas del Atlas** (bibliografía, colecciones de referencia de otros museos), y la
  conciliación entre varias fuentes.
- **Reingesta comparativa** contra una instantánea anterior.
- **Condiciones de observación** (magnificación, iluminación) por característica.
- **Conjunto de confusión** declarado. Los pares que la base no separa aparecen de forma empírica
  en los resultados del conjunto de control (RF-14, RF-15).
- **Orden de observación recomendado.**
- **Validación estructural** automática de la base.
- **Historial de cambios** por afirmación.

---

## Riesgos y Dependencias

### Riesgos

- **R-01** — Riesgo: **La fuente desaparece o cambia.** El Atlas responde solo por HTTP y su
  sucesión es incierta. → mitigación: instantánea versionada en vez de dependencia en vivo;
  operación sin red (`RNF-03`).
- **R-02** — Riesgo: **Datos sucios.** El parseo ingenuo pierde o inventa valores
  silenciosamente. → mitigación: parseo robusto especificado contra los casos reales (`RF-05`);
  el restaurador arbitra las variantes (`RF-06`).
- **R-03** — Riesgo: **Cobertura desigual.** Procesos con un solo espécimen producen rangos
  artificialmente estrechos que parecen conocimiento. → mitigación: cobertura visible por proceso
  (`RF-11`); distinción explícita entre excluyente y sin datos (`RF-09`).
- **R-04** — Riesgo: **El esfuerzo de carga se abandona** antes de que el conjunto de control sea
  significativo. → mitigación: priorizar por acervo (`RF-12`); borradores precargados para no
  arrancar de una pantalla en blanco (`RF-08`).
- **R-05** — Riesgo: **El esquema no alcanza.** Las once facetas podrían no bastar para
  discriminar casos reales. → mitigación: `AC-04` lo detecta mientras cambiar el esquema todavía
  es barato.
- **R-06** — Riesgo: **La base termina reflejando el Atlas y no al restaurador.** → mitigación: lo
  excluyente no se puede importar: solo él lo puede cargar (`RF-09`, `RF-10`).
- **R-07** — Riesgo: **IPI no autoriza la descarga automatizada o el uso de los datos.** El sitio
  publica solo "©2026 Image Permanence Institute (IPI)", sin términos de uso ni licencia
  explícitos (revisado el 2026-10-14). → mitigación: pedir el permiso antes de construir la
  ingesta (`D-07`); limitar lo descargado al catálogo y la matriz, sin imágenes ni prosa (ver
  Fuera de Alcance); uso interno del museo, sin redistribución; atribución visible (`RF-16`).

### Dependencias

- **D-01** — Dependencia: el sitio del Graphics Atlas (`graphicsatlas.org`, por HTTP) disponible
  durante la ingesta, con `/identification/`, `/change_process_idpage/` y
  `/json_process_keyword_list/`.
- **D-02** — Dependencia: conexión a red durante la ingesta y solo durante la ingesta (`RNF-03`,
  `RNF-06`).
- **D-03** — Dependencia: la metodología de IPI *Photographic Process Identification Methodology
  and Controlled Vocabulary*, como referencia que el restaurador consulta al elegir los términos
  canónicos (`RF-06`). La herramienta no la importa ni verifica la alineación.
- **D-04** — Dependencia: un conjunto de control de obras ya dictaminadas por el restaurador, con
  sus observaciones por faceta, con la composición mínima que pide `AC-04`, y el porcentaje de
  acierto que él acuerde al empezar, 80 % si no fija otro (`RF-13`, `AC-04`).
- **D-05** — Dependencia: la confirmación del restaurador de la clasificación en tres niveles
  (típico / posible / excluyente) en lugar de una binaria (compatible / incompatible).
- **D-06** — Dependencia: tiempo del restaurador para cargar afirmaciones y correr el conjunto de
  control.
- **D-07** — Dependencia: autorización de IPI, por escrito, para descargar de forma automatizada
  el catálogo y la matriz del Graphics Atlas y usarlos dentro del museo, obtenida antes de la
  primera ingesta (`R-07`). La gestiona el museo, no la herramienta.

---

## Stack Tecnológico

Cada decisión responde a un requerimiento; si el requerimiento cambia, la decisión se revisa.

| Componente | Decisión | Por qué |
|---|---|---|
| Plataforma | Windows 11 | Es la máquina del restaurador. |
| Aplicación | **.NET 10 (LTS)**, publicada *self-contained* y *single-file*, sin instalador | Ejecutable que no requiere el runtime de .NET instalado, ni instalación ni permisos de administrador, y arranca por debajo de los 5 s (`RNF-01`). Es el lenguaje que domina quien lo construye, lo que hace viable el plazo. |
| Interfaz | **WPF**, con `DataGrid` para las tablas | Fichas de proceso, tablas de clasificación y reportes del conjunto de control (`RF-08`–`RF-15`). |
| Núcleo | Biblioteca C# separada de la interfaz: `HttpClient` (HTTP), **AngleSharp** (HTML), `System.Text.Json` (JSON), `SHA256` (hash) | Ingesta reanudable (`RF-01`–`RF-04`, `RNF-08`), parseo robusto (`RF-05`) y ejecución del conjunto de control (`RF-14`, `RF-15`), testeables sin la interfaz. |
| Persistencia | **SQLite** (`Microsoft.Data.Sqlite`, que trae su propio SQLite), en modo WAL, una transacción por cada afirmación guardada | Sin servidor ni motor externo (`RNF-02`); un cierre abrupto no pierde nada guardado (`RNF-05`); consultas locales por debajo de 500 ms (`RNF-08`). |
| Datos | Una carpeta junto al ejecutable con la base SQLite y los recursos crudos de cada instantánea, guardados con su hash | Se respalda y se restaura copiando la carpeta (`RNF-04`); cada dato remite a su instantánea (`RF-04`). |
| Red | Solo en la ingesta. Sin actualizador automático ni telemetría | `RNF-03`, `RNF-06`. |
| Pruebas | Pruebas unitarias con **xUnit** sobre el núcleo, con recursos reales de una instantánea como fixtures | El parseo no pierde ni inventa valores (`RF-05`, `AC-03`); el conjunto de control da resultados y explicaciones correctos (`AC-18`, `AC-19`). |

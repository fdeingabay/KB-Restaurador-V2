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

**Quién:** Un restaurador del museo. Experto en su dominio; no programador. No tiene permisos de
administrador en su máquina ni acceso a infraestructura del museo.

**Qué necesita:** Cargar conocimiento en ratos sueltos entre otras tareas, poder cerrar la
aplicación en cualquier momento sin perder nada, y retomar sabiendo dónde había quedado. Partir
de lo que ya trae el Atlas en lugar de una pantalla en blanco, y ver si lo que cargó reproduce
sus dictámenes, y por qué no cuando no lo hace.

---

## Objetivos

- **Validar el esquema**: saber, con el conjunto de control, si las afirmaciones típico / posible /
  excluyente sobre las once facetas reproducen los dictámenes del restaurador.
  **Criterio de éxito del MVP:** con un conjunto de control de al menos **20 obras**, con al menos
  una obra de cada proceso marcado como presente en el acervo (RF-21), y el umbral que el
  restaurador acordó al empezar (D-04; **80 %** si no fijó otro), al ejecutarlo contra la base hay
  **0 resultados incompatibles** y el resultado es **mismo proceso** (RF-29) en al menos ese
  porcentaje de obras, según el resumen de RF-31. *No cumplirlo no es un fallo del software:
  señala que falta conocimiento o que el esquema no alcanza. Es la pregunta que este MVP existe
  para responder. La corrección del software la verifican AC-37 y AC-38.*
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
  de su grupo y sus especímenes con Id y nombre.
- **RF-03** — El sistema debe descargar la matriz completa de vectores de característica desde
  `/json_process_keyword_list/`.
- **RF-04** — El sistema debe registrar la ingesta como una **instantánea identificada**:
  fecha, URL y hash de cada recurso descargado.
- **RF-05** — El sistema debe vincular cada dato importado con la instantánea de la que salió.
- **RF-06** — El sistema debe reanudar una ingesta interrumpida sin volver a descargar los
  recursos ya obtenidos.
- **RF-07** — El sistema debe mostrar, después de cada pedido de la ingesta, la cantidad de
  recursos descargados y, una vez conocido el catálogo, el total a descargar.

### Normalización

- **RF-08** — El sistema debe parsear los vectores de característica de forma robusta frente a la
  suciedad comprobada en la matriz: comas dentro de los valores, comas URL-encodeadas y espacios
  sobrantes alrededor de los separadores. El parseo no debe perder ni inventar valores, y no
  corrige capitalización, espacios internos ni typos: esas variantes las resuelven RF-09 a RF-11.
- **RF-09** — El sistema debe detectar, dentro de cada faceta de la matriz JSON, **grupos** de
  valores que pueden ser variantes de un mismo valor (p. ej. `Brwon`, `black` / `Black`,
  `Applied Color` / `Applied color`). Dos valores quedan en el mismo grupo si coinciden
  ignorando mayúsculas y todos los espacios, o si su distancia de Levenshtein es de 2 o menos;
  un grupo reúne todos los valores conectados por esa relación.
- **RF-10** — El sistema debe presentarle cada grupo al restaurador para que elija el término
  canónico y marque cuáles de los demás valores son variantes suyas. Nada se fusiona sin su
  elección; los valores no marcados, o todos si rechaza el grupo, quedan como distintos.
- **RF-11** — El sistema debe registrar como alias del término canónico los valores marcados
  como variantes.
- **RF-12** — El sistema debe permitir cargar y modificar, de forma opcional, un término en
  español para cada término canónico.

### Curaduría

- **RF-13** — El sistema debe definir las facetas en dos niveles: **observaciones** (color/tono,
  deterioro, brillo, estructura de imagen, estructura de capas), que se miran en la obra, y
  **contexto** (tipo de objeto, formato, época, asunto, soporte, textura de superficie), que
  acotan el universo antes de recurrir al instrumental. La separación es de presentación: en la
  regla de RF-29 todas las facetas cuentan por igual.
- **RF-14** — El sistema debe proponer, para cada proceso, un **borrador** del rango de cada
  faceta, agregando los vectores de sus especímenes.
- **RF-15** — El sistema debe indicar, para cada valor del vocabulario de la faceta, en cuántos
  de los especímenes del proceso aparece (N de M; 0 de M si no está en el borrador). Un espécimen
  cuenta para un término canónico si tiene ese término o cualquiera de sus alias, y cuenta una
  sola vez aunque tenga varios.
- **RF-16** — El sistema debe permitir clasificar, para cada proceso, cada valor del
  vocabulario canónico de cada faceta, esté o no en su borrador, como **típico** (lo que se
  espera del proceso), **posible** (ocurre, pero no es característico), **excluyente** (es
  incompatible con el proceso y lo descarta) o **sin datos** (no determinado). Ningún par pasa a
  excluyente si el restaurador no lo clasifica así.
- **RF-17** — El sistema debe permitir cambiar en cualquier momento la clasificación de un par
  ya clasificado; pasarlo a **sin datos** retira la afirmación.
- **RF-18** — El sistema debe permitir clasificar los pares de un proceso en forma parcial, sin
  obligar a recorrerlos todos de una vez; los pares no clasificados figuran como **sin datos**.
- **RF-19** — El sistema debe exigir fuente en toda afirmación: URL del Atlas con su instantánea, o
  "criterio del restaurador" con justificación opcional. No se puede guardar una afirmación sin
  fuente.
- **RF-20** — El sistema debe mostrar por proceso su cobertura: cantidad de especímenes, cantidad
  de afirmaciones cargadas y cantidad de facetas sin datos, como señal explícita de confianza.
  Cuenta como afirmación cada par clasificado como típico, posible o excluyente; una faceta está
  sin datos si el proceso no tiene ninguna afirmación en ella.
- **RF-21** — El sistema debe permitir marcar y desmarcar qué procesos están presentes en el
  acervo del museo.
- **RF-22** — El sistema debe permitir filtrar la lista de procesos para mostrar solo los
  marcados como presentes en el acervo.
- **RF-23** — El sistema debe permitir buscar procesos por una parte de su nombre, sin distinguir
  mayúsculas.
- **RF-24** — El sistema debe abrir, al iniciar, la ficha del último proceso que el restaurador
  tenía abierto; si nunca abrió ninguna, debe abrir la pantalla principal.

### Validación

- **RF-25** — El sistema debe permitir cargar, por formulario y obra por obra, un **conjunto de
  control**: obras que el restaurador ya dictaminó, cada una con el proceso que él determinó y
  sus observaciones por faceta, elegidas del vocabulario canónico, con uno o más valores en cada
  faceta observada y la posibilidad de dejar facetas sin observar.
- **RF-26** — El sistema debe rechazar el guardado de una obra sin proceso dictaminado, sin
  ningún valor observado o con algún valor fuera del vocabulario canónico.
- **RF-27** — El sistema debe permitir editar los valores y el proceso dictaminado de una obra
  del conjunto de control, con las mismas reglas de RF-26.
- **RF-28** — El sistema debe permitir borrar una obra del conjunto de control.
- **RF-29** — El sistema debe ejecutar el conjunto de control contra la base y reportar, obra por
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
- **RF-30** — El sistema debe explicar cada resultado: qué observación descartó qué procesos y qué
  afirmación lo sustenta, y, para cada candidato no descartado, qué valores observados
  coincidieron como típicos y cuáles como posibles. Un resultado sin explicación no sirve para
  corregir la base.
- **RF-31** — El sistema debe mostrar, en cada ejecución del conjunto de control, la cantidad y el
  porcentaje de obras con cada uno de los tres resultados de RF-29.

### Atribución

- **RF-32** — El sistema debe mostrar en la pantalla principal el aviso de copyright
  `©2026 Image Permanence Institute (IPI)`, tal como lo publica el sitio, y la URL de la fuente,
  `http://graphicsatlas.org`.

---

## Requerimientos No Funcionales

- **RNF-01** — Ejecutable portable: se abre con doble clic, sin instalación y sin permisos de
  administrador. Desde el doble clic hasta que la pantalla inicial (RF-24) se muestra completa y
  responde a la primera acción del restaurador: **< 5 s**.
- **RNF-02** — **0** servidores, servicios o motores de base de datos aparte del propio
  ejecutable; **0** componentes que el área de sistemas tenga que aprovisionar.
- **RNF-03** — Una vez hecha la ingesta, el **100 %** de las funciones, salvo la ingesta, opera
  sin red.
- **RNF-04** — El **100 %** de los datos está en **1** carpeta local junto al ejecutable;
  copiarla respalda todo y copiarla de vuelta lo restaura.
- **RNF-05** — Trabajo incremental y durable: un cierre abrupto pierde **0 datos guardados** por
  el restaurador (afirmaciones, decisiones sobre variantes, términos en español, marcas de
  acervo y obras del conjunto de control); solo puede perderse la edición en curso.
- **RNF-06** — Sin telemetría ni envío de datos a terceros: **0** conexiones salientes fuera de la
  ingesta; durante la ingesta, el **100 %** de los pedidos van a las tres rutas de D-01 en
  `graphicsatlas.org` (`/identification/`, `/change_process_idpage/` y
  `/json_process_keyword_list/`).
- **RNF-07** — El **100 %** de los textos de la interfaz en español. Cada valor del vocabulario
  se muestra con su término en inglés tal como lo usa el Atlas y, si el restaurador lo cargó
  (RF-12), con su término en español; **0** términos en español que no haya cargado el
  restaurador.
- **RNF-08** — Buscar un proceso, abrir su ficha y guardar una afirmación responden en
  **< 500 ms p95**.
- **RNF-09** — La ingesta hace los pedidos al Atlas de a uno, con al menos **1 s** entre
  pedidos, para no cargar el sitio.

---

## Criterios de Aceptación

### Ingesta

- **AC-01 (RF-01):** Dado un recurso `/identification/` de prueba que incluye un proceso que no
  existe en el Atlas, cuando se descubre el catálogo, entonces ese proceso aparece con su nombre
  y su `process_id`, y la cantidad de procesos registrados es igual a la cantidad listada en el
  recurso.
- **AC-02 (RF-02):** Dado una instantánea ingestada, cuando se compara cada proceso con su recurso
  `/change_process_idpage/` guardado, entonces su grupo y su lista de especímenes (Id y nombre)
  coinciden exactamente, con **0 especímenes faltantes o sobrantes**.
- **AC-03 (RF-03):** Dado una instantánea ingestada, cuando se compara la matriz registrada con el
  recurso `/json_process_keyword_list/` guardado, entonces cada entrada del recurso está
  registrada, con **0 entradas faltantes o sobrantes**.
- **AC-04 (RF-04):** Dado un armador sin ninguna instantánea cargada y con acceso a la red
  (D-02), cuando el restaurador inicia la ingesta con una sola acción desde la interfaz, entonces
  la ingesta termina sin ninguna otra intervención, y queda registrada una instantánea con su
  fecha y, para cada recurso descargado, su URL y su hash; el hash registrado de cada recurso
  coincide con el del archivo guardado en la carpeta de datos.
- **AC-05 (RF-05):** Dado una instantánea ingestada, cuando se consulta en la base cada dato
  importado (proceso, grupo, espécimen y entrada de la matriz), entonces cada uno remite a una
  instantánea registrada, con **0 datos importados sin instantánea**.
- **AC-06 (RF-06, RF-07):** Dado una ingesta interrumpida después de descargar N recursos,
  cuando el restaurador la vuelve a iniciar, entonces el progreso arranca en N, no se vuelve a
  pedir ninguno de esos N recursos, y después de cada pedido el contador de descargados aumenta
  en 1.
- **AC-07 (RF-07):** Dado una ingesta iniciada sin ninguna instantánea previa, cuando termina de
  descargarse el catálogo, entonces el progreso muestra un total a descargar, y al terminar la
  ingesta la cantidad de recursos descargados es igual a ese total.

### Normalización

- **AC-08 (RF-08):** Dado vectores reales de la instantánea que presentan cada caso de suciedad de
  RF-08 (coma dentro de un valor, coma URL-encodeada y espacios sobrantes alrededor de un
  separador), cada uno con su lista de valores esperada escrita a mano, cuando se parsean,
  entonces la lista obtenida coincide exactamente con la esperada en cantidad, orden y texto:
  **0 valores perdidos, 0 inventados**.
- **AC-09 (RF-08):** Dado un vector con un valor con capitalización distinta de otro, uno con un
  espacio interno doble y uno con un typo, cuando se parsea, entonces esos tres valores quedan
  con el mismo texto que en la matriz.
- **AC-10 (RF-09, RF-10):** Dado una matriz con `Brown` y `Brwon`, `black` y `Black`, y
  `Applied Color` y `Applied color` en la misma faceta, cuando se ejecuta la detección de
  variantes, entonces cada par queda dentro de un mismo grupo propuesto y ningún valor se
  fusiona hasta que el restaurador elige el término canónico.
- **AC-11 (RF-10):** Dado el grupo propuesto de `Brown` / `Brwon`, cuando el restaurador lo
  rechaza, entonces ambos figuran como valores distintos en la ficha de los procesos que los
  tienen.
- **AC-12 (RF-10, RF-11):** Dado un grupo propuesto con tres valores `A`, `B` y `C`, cuando el
  restaurador elige `A` como canónico y marca solo `B` como variante, entonces `B` queda
  registrado como alias de `A`, y `C` sigue apareciendo en la ficha como un valor distinto.
- **AC-13 (RF-09):** Dado tres valores `A`, `B` y `C` de una misma faceta, con `A`≈`B`,
  `B`≈`C`, y `A` y `C` a distancia de Levenshtein mayor que 2, cuando se ejecuta la detección de
  variantes, entonces los tres aparecen en un solo grupo.
- **AC-14 (RF-10, RF-11):** Dado la matriz JSON con la suciedad descrita en RF-08 y sus variantes
  ya resueltas por el restaurador, cuando abre la ficha de cualquier proceso, entonces cada
  valor aparece una sola vez, con su término canónico, y quedan **0 variantes sin mapear**.
- **AC-15 (RF-12, RNF-07):** Dado un término canónico con término en español cargado y otro sin
  él, cuando el restaurador recorre las pantallas, entonces todos los textos de la interfaz
  están en español, el primer valor se muestra con su término en español y en inglés, y el
  segundo solo en inglés, tal como figura en el Atlas.
- **AC-16 (RF-12):** Dado un término canónico con término en español cargado, cuando el
  restaurador lo modifica, cierra y reabre la aplicación, entonces se muestra el término nuevo y
  no el anterior.

### Curaduría

- **AC-17 (RF-13):** Dado una instantánea ingestada, cuando el restaurador abre la ficha de un
  proceso, entonces las facetas aparecen separadas en observaciones (color/tono, deterioro,
  brillo, estructura de imagen, estructura de capas) y contexto (tipo de objeto, formato, época,
  asunto, soporte, textura de superficie).
- **AC-18 (RF-14, RF-15):** Dado un proceso con M especímenes en la matriz, cuando se abre su
  ficha, entonces cada faceta muestra todos los valores de su vocabulario, cada uno con N de M,
  donde N es la cantidad de esos especímenes que lo tienen, y los valores con N > 0 son
  exactamente la unión de los valores de sus especímenes (el borrador; p. ej. M = 31 en Silver
  Gelatin, M = 1 en Bromoil).
- **AC-19 (RF-15):** Dado un proceso con un espécimen que tiene `Black`, otro que tiene `black`
  y otro que tiene los dos, con `Black` elegido como canónico y `black` como su alias, cuando se
  abre su ficha, entonces `Black` indica 3 de M y `black` no aparece como valor aparte.
- **AC-20 (RF-14, RF-16):** Dado una instantánea recién ingestada y ninguna afirmación cargada,
  cuando se abre la ficha de cualquier proceso, entonces hay **0 pares excluyentes**,
  incluidos los valores que ningún espécimen del proceso tiene.
- **AC-21 (RF-16):** Dado una base con X pares excluyentes, cuando se resuelve un grupo de
  variantes o se ejecuta el conjunto de control, entonces la base sigue teniendo exactamente X
  pares excluyentes.
- **AC-22 (RF-16):** Dado un proceso y un valor del vocabulario canónico que ninguno de sus
  especímenes tiene, cuando se abre su ficha, entonces ese valor aparece en su faceta como
  "0 de M" y sin datos, y el restaurador puede clasificarlo como excluyente con fuente; al cerrar
  y reabrir, la clasificación se conserva.
- **AC-23 (RF-17):** Dado un par clasificado como típico con fuente, cuando el restaurador lo
  pasa a posible y después a sin datos, entonces tras cada cambio la ficha y la cobertura
  (RF-20) muestran el estado nuevo, y al final el par no cuenta como afirmación.
- **AC-24 (RF-18):** Dado la ficha de un proceso, cuando el restaurador clasifica solo parte de
  los pares y cierra la aplicación, entonces al reabrir los pares clasificados conservan su
  estado y los demás figuran como sin datos.
- **AC-25 (RF-19):** Dado una afirmación sin fuente, cuando el restaurador intenta guardarla,
  entonces el sistema no la guarda; en consecuencia, la base tiene **0 afirmaciones sin fuente**.
- **AC-26 (RF-19):** Dado una afirmación con fuente "URL del Atlas" y su instantánea, y otra con
  fuente "criterio del restaurador" sin justificación, cuando el restaurador las guarda, entonces
  las dos quedan guardadas, cada una con su fuente.
- **AC-27 (RF-20):** Dado un proceso con E especímenes en la instantánea y A afirmaciones
  cargadas, repartidas en F de las 11 facetas, cuando se muestra su cobertura, entonces muestra
  E especímenes, A afirmaciones y 11 − F facetas sin datos.
- **AC-28 (RF-21, RF-22):** Dado N procesos marcados como presentes en el acervo, cuando el
  restaurador activa el filtro, entonces la lista muestra exactamente esos N procesos.
- **AC-29 (RF-21, RF-22):** Dado el filtro de acervo activo con N procesos, cuando el
  restaurador desmarca uno, entonces la lista filtrada muestra N−1 y ese proceso ya no figura.
- **AC-30 (RF-23):** Dado el catálogo de una instantánea, cuando el restaurador busca un fragmento
  de nombre, entonces la lista muestra exactamente los procesos cuyo nombre contiene ese
  fragmento, sin distinguir mayúsculas: **0 faltantes y 0 sobrantes**.
- **AC-31 (RF-24):** Dado el restaurador con la ficha de un proceso abierta, cuando cierra la
  aplicación, normalmente o por un corte, y la vuelve a abrir, entonces se muestra la ficha de
  ese mismo proceso.
- **AC-32 (RF-24):** Dado una aplicación en la que nunca se abrió la ficha de un proceso, cuando
  se inicia, entonces se muestra la pantalla principal.

### Validación

- **AC-33 (RF-25):** Dado el vocabulario canónico resuelto, cuando el restaurador carga una obra
  con valores en algunas facetas (y más de uno en alguna) y el proceso que dictaminó, y cierra y
  reabre la aplicación, entonces la obra conserva sus valores y su proceso.
- **AC-34 (RF-26):** Dado el formulario de una obra de control, cuando el restaurador intenta
  guardarla sin proceso dictaminado, sin ningún valor observado o con un valor fuera del
  vocabulario canónico, entonces, en cada uno de los tres casos, el sistema no la guarda.
- **AC-35 (RF-27):** Dado una obra de control guardada, cuando el restaurador cambia su
  proceso dictaminado y uno de sus valores, y cierra y reabre la aplicación, entonces la obra
  conserva los cambios.
- **AC-36 (RF-28):** Dado una obra de control guardada, cuando el restaurador la borra,
  entonces deja de figurar en el conjunto de control y no aparece en la siguiente ejecución.
- **AC-37 (RF-29):** Dado una base y un conjunto de control de prueba con el resultado y el orden
  esperados de cada obra calculados a mano según la regla de RF-29, que cubren al menos: descarte
  por un excluyente de observación y por uno de contexto, una obra con varios valores en una
  faceta, una faceta no observada, un valor sin datos, un desempate por posibles, un empate en
  el primer lugar y una obra sin ningún candidato, cuando se ejecuta el conjunto de control,
  entonces cada obra obtiene exactamente el resultado y el orden esperados.
- **AC-38 (RF-30):** Dado el conjunto de control de prueba de AC-37, cuando se ejecuta, entonces la
  explicación de cada obra cita, para cada proceso descartado, la afirmación excluyente que lo
  descartó junto con su fuente (RF-19), y para cada candidato no descartado, los valores
  observados que coincidieron como típicos y como posibles; no hay **ningún proceso descartado
  sin afirmación citada**.
- **AC-39 (RF-31):** Dado el conjunto de control de prueba de AC-37, cuando se ejecuta, entonces el
  resumen muestra, para cada resultado, la misma cantidad que surge de contar el reporte obra por
  obra, y su porcentaje sobre el total de obras.

### Atribución

- **AC-40 (RF-32):** Dado la aplicación recién abierta, cuando se muestra la pantalla principal,
  entonces, sin ninguna acción del restaurador, se ven el aviso
  `©2026 Image Permanence Institute (IPI)` y la URL `http://graphicsatlas.org`.

### No funcionales

- **AC-41 (RNF-01):** Dado el `.exe` copiado en una carpeta de la máquina del restaurador, sin
  permisos de administrador y con la base completa (ver AC-49), cuando hace doble clic, entonces
  la aplicación abre sin pedir instalación ni elevación, y en **< 5 s** la pantalla inicial
  (RF-24) se muestra completa y responde a la primera acción del restaurador.
- **AC-42 (RNF-02):** Dado una máquina con Windows 11 sin el runtime de .NET ni ningún motor de
  base de datos instalados, cuando el restaurador abre el ejecutable, entonces todas las
  funciones están disponibles y no corre ningún servicio ni proceso aparte del propio
  ejecutable.
- **AC-43 (RNF-03):** Dado una instantánea ya ingestada, cuando se desconecta la red, entonces
  todas las funciones salvo la ingesta siguen disponibles.
- **AC-44 (RNF-04):** Dado una instantánea ingestada y al menos un dato guardado de cada uno de
  los cinco tipos de RNF-05, cuando se copia la carpeta de datos, junto con el `.exe`, a otra
  ubicación o máquina y se abre desde ahí, entonces están la instantánea y todos esos datos.
- **AC-45 (RNF-04):** Dado una copia de respaldo de la carpeta de datos, cuando el restaurador
  hace cambios en la aplicación y después copia el respaldo de vuelta sobre la carpeta original,
  entonces al abrir la aplicación se ven los datos del respaldo y no los cambios posteriores.
- **AC-46 (RNF-05):** Dado al menos un dato guardado de cada uno de los cinco tipos de RNF-05,
  cuando se corta la energía, entonces al reabrir se conservan todos (**0 datos guardados
  perdidos**).
- **AC-47 (RNF-06):** Dado la aplicación en uso fuera de la ingesta, cuando se monitorea el
  tráfico de red, entonces hay **0 conexiones salientes**.
- **AC-48 (RNF-06):** Dado una ingesta en curso, cuando se registran los pedidos que hace,
  entonces el 100 % son a `/identification/`, `/change_process_idpage/` o
  `/json_process_keyword_list/` de `graphicsatlas.org`, con **0 pedidos a otras rutas o
  destinos** (imágenes, PDF, prosa).
- **AC-49 (RNF-08):** Dado una base completa (todos los pares proceso-valor de todos los procesos
  de la instantánea clasificados y un conjunto de control de al menos 20 obras cargado), cuando
  el restaurador busca un proceso, abre su ficha o guarda una afirmación, en la máquina del
  restaurador, entonces cada operación responde en **< 500 ms p95**.
- **AC-50 (RNF-09):** Dado una ingesta en curso, cuando se registran los pedidos que hace al
  Atlas, entonces nunca hay dos pedidos simultáneos ni dos pedidos separados por **menos de
  1 s**.

---

## Prioridad de Entrega

No saca nada del alcance: indica qué terminar primero si el plazo no alcanza para todo. Los RNF
de durabilidad, portabilidad y red (RNF-01 a RNF-07), con sus criterios (AC-41 a AC-48), valen
desde la primera tanda.

1. **Base cargable**: ingesta con ritmo limitado, parseo, variantes, curaduría, reapertura en la
   última ficha y atribución (RF-01 a RF-05, RF-08 a RF-19, RF-24, RF-32, RNF-09; AC-01 a AC-05,
   AC-08 a AC-26, AC-31, AC-32, AC-40, AC-50).
2. **Medición**: conjunto de control, regla de decisión, explicaciones y resumen (RF-25 a RF-31;
   AC-33 a AC-39). Es la pregunta que el MVP existe para responder: si el plazo aprieta, esta
   tanda va antes que la tercera.
3. **Apoyo a la carga**: cobertura, acervo, búsqueda, ingesta reanudable con progreso y
   rendimiento (RF-06, RF-07, RF-20 a RF-23, RNF-08; AC-06, AC-07, AC-27 a AC-30, AC-49).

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
  pares, edición concurrente ni control de acceso. Por eso no hay criterio de aceptación de
  control de acceso: no hay otros usuarios cuyos datos aislar.
- **Que la herramienta modifique el Atlas o interactúe con IPI.** La relación con la fuente es de
  lectura, en un sentido, y por instantáneas.
- **Contenido del Atlas más allá del catálogo y la matriz**: la prosa de las fichas de proceso
  (fechas de uso, nombres alternativos, características clave, `What to look for`), las guías
  visuales en PDF y sus láminas de referencia, y las imágenes de ejemplo.
- **Fuentes distintas del Atlas** (bibliografía, colecciones de referencia de otros museos), y la
  conciliación entre varias fuentes.
- **Reingesta.** Cada base tiene una sola instantánea: una vez completa la ingesta, no se inicia
  otra. Tampoco hay reingesta comparativa contra una instantánea anterior. Si el Atlas cambia, el
  restaurador sigue trabajando con su instantánea (R-01).
- **Condiciones de observación** (magnificación, iluminación) por característica.
- **Conjunto de confusión** declarado. Los pares que la base no separa aparecen de forma empírica
  en los resultados del conjunto de control (RF-29, RF-30).
- **Orden de observación recomendado.**
- **Validación estructural** automática de la base.
- **Historial de cambios** por afirmación.
- **Revertir una decisión sobre variantes.** Elegir el canónico y marcar los alias es definitivo.
- **Agregar valores al vocabulario** que no estén en la matriz del Atlas. El vocabulario canónico
  sale solo de la matriz (RF-09 a RF-11); una observación sin término en el vocabulario no se
  puede cargar.
- **Carga masiva o importación del conjunto de control** (CSV, planilla). La carga es solo por
  formulario (RF-25).
- **Exportar o imprimir los reportes** de una ejecución del conjunto de control.
- **Historial de ejecuciones** del conjunto de control. Cada ejecución se calcula de nuevo y no se
  guarda.
- **Umbral guardado en la app y veredicto automático** ("alcanzado" / "no alcanzado"). El
  restaurador compara el resumen de RF-31 con el umbral acordado (D-04).

---

## Riesgos y Dependencias

### Riesgos

- **R-01** — Riesgo: **La fuente desaparece o cambia.** El Atlas responde solo por HTTP y su
  sucesión es incierta. → mitigación: instantánea versionada en vez de dependencia en vivo;
  operación sin red (`RNF-03`).
- **R-02** — Riesgo: **Datos sucios.** El parseo ingenuo pierde o inventa valores
  silenciosamente. → mitigación: parseo robusto especificado contra los casos reales (`RF-08`);
  el restaurador arbitra las variantes (`RF-09`–`RF-11`).
- **R-03** — Riesgo: **Cobertura desigual.** Procesos con un solo espécimen producen rangos
  artificialmente estrechos que parecen conocimiento. → mitigación: cobertura visible por proceso
  (`RF-20`); distinción explícita entre excluyente y sin datos (`RF-16`).
- **R-04** — Riesgo: **El esfuerzo de carga se abandona** antes de que el conjunto de control sea
  significativo. → mitigación: priorizar por acervo (`RF-21`, `RF-22`); borradores precargados
  para no arrancar de una pantalla en blanco (`RF-14`).
- **R-05** — Riesgo: **El esquema no alcanza.** Las once facetas podrían no bastar para
  discriminar casos reales. → mitigación: el criterio de éxito del MVP (Objetivos) lo detecta
  mientras cambiar el esquema todavía es barato.
- **R-06** — Riesgo: **La base termina reflejando el Atlas y no al restaurador.** → mitigación: lo
  excluyente no se puede importar: solo él lo puede cargar (`RF-16`, `RF-19`).
- **R-07** — Riesgo: **IPI no autoriza la descarga automatizada o el uso de los datos.** El sitio
  publica solo "©2026 Image Permanence Institute (IPI)", sin términos de uso ni licencia
  explícitos (revisado el 2026-10-14). → mitigación: pedir el permiso antes de construir la
  ingesta (`D-07`); limitar lo descargado al catálogo y la matriz, sin imágenes ni prosa (ver
  Fuera de Alcance); uso interno del museo, sin redistribución; atribución visible (`RF-32`).
- **R-08** — Riesgo: **Grupos de variantes demasiado grandes.** Con distancia ≤ 2 y grupos
  encadenados (`RF-09`), los valores cortos de una faceta pueden quedar en un único grupo grande,
  difícil de arbitrar. → mitigación: el restaurador marca solo las variantes reales y el resto
  queda como valores distintos (`RF-10`); si pasa con los datos reales, se revisa la regla de
  `RF-09` antes de implementarla.

### Dependencias

- **D-01** — Dependencia: el sitio del Graphics Atlas (`graphicsatlas.org`, por HTTP) disponible
  durante la ingesta, con `/identification/`, `/change_process_idpage/` y
  `/json_process_keyword_list/`.
- **D-02** — Dependencia: conexión a red durante la ingesta y solo durante la ingesta (`RNF-03`,
  `RNF-06`).
- **D-03** — Dependencia: la metodología de IPI *Photographic Process Identification Methodology
  and Controlled Vocabulary*, como referencia que el restaurador consulta al elegir los términos
  canónicos (`RF-10`). La herramienta no la importa ni verifica la alineación.
- **D-04** — Dependencia: un conjunto de control de obras ya dictaminadas por el restaurador, con
  sus observaciones por faceta, con la composición mínima que pide el criterio de éxito del MVP
  (Objetivos), y el porcentaje de acierto que él acuerde al empezar, 80 % si no fija otro
  (`RF-25`).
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
| Interfaz | **WPF**, con `DataGrid` para las tablas | Fichas de proceso, tablas de clasificación y reportes del conjunto de control (`RF-14`–`RF-31`). |
| Núcleo | Biblioteca C# separada de la interfaz: `HttpClient` (HTTP), **AngleSharp** (HTML), `System.Text.Json` (JSON), `SHA256` (hash) | Ingesta reanudable (`RF-01`–`RF-07`, `RNF-09`), parseo robusto (`RF-08`) y ejecución del conjunto de control (`RF-29`–`RF-31`), testeables sin la interfaz. |
| Persistencia | **SQLite** (`Microsoft.Data.Sqlite`, que trae su propio SQLite), en modo WAL, una transacción por cada dato guardado | Sin servidor ni motor externo (`RNF-02`); un cierre abrupto no pierde nada guardado (`RNF-05`); consultas locales por debajo de 500 ms (`RNF-08`). |
| Datos | Una carpeta junto al ejecutable con la base SQLite y los recursos crudos de cada instantánea, guardados con su hash | Se respalda y se restaura copiando la carpeta (`RNF-04`); cada dato remite a su instantánea (`RF-04`, `RF-05`). |
| Red | Solo en la ingesta. Sin actualizador automático ni telemetría | `RNF-03`, `RNF-06`. |
| Pruebas | Pruebas unitarias con **xUnit** sobre el núcleo, con recursos reales de una instantánea como fixtures | El parseo no pierde ni inventa valores (`RF-08`, `AC-08`, `AC-09`); el conjunto de control da resultados y explicaciones correctos (`AC-37`–`AC-39`). |

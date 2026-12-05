# Registro de horas (Hoja de tiempo)

Un **registro de horas** anota el tiempo que un profesional trabajó en un asunto, en un día: el **asunto**, el **tipo de actividad**, la **fecha**, el **tiempo** y la **descripción** de lo que se hizo (el texto que el cliente verá en la factura). Los registros forman la **Hoja de tiempo**, en **Tiempo › Hoja de tiempo**, y más adelante se facturarán.

## La pantalla de la Hoja de tiempo

La Hoja de tiempo muestra tus registros, una semana a la vez. En esta pantalla:

- [registras horas](#registrar-horas-rapidamente) con **Registrar horas** y mides el tiempo con los [cronómetros](#cronometros);
- ves la semana en [lista](#la-semana) o en [cuadrícula](#cuadricula-semanal), o el [mes](#calendario-mensual);
- [editas, duplicas, copias y eliminas](#editar-duplicar-y-eliminar) registros desde el menú **Acciones** de cada fila, o copias la semana anterior;
- [ordenas, filtras y exportas](#ordenar-filtrar-y-exportar) la lista;
- sigues el [cierre de horas](#cierre-de-horas), en el aviso sobre la lista, y la [aprobación](#aprobacion-de-horas) de cada registro, en la columna **Aprobación**.

## Registrar horas rápidamente

1. En **Hoja de tiempo**, haz clic en **Registrar horas** (o usa **Nuevo › Registro de horas**, o **Registrar horas** en el menú **Acciones** de un asunto o en la pantalla del asunto, que ya trae el asunto elegido).
2. Elige el **asunto** entre los recientes y favoritos, o escribe el código, el CNPJ del cliente o palabras del título o del cliente (ver [Encontrar el asunto](#encontrar-el-asunto)).
3. Elige el **tipo de actividad**.
4. Revisa la **fecha** (hoy, por defecto) e ingresa el **tiempo** (ver [Cómo ingresar el tiempo](#como-ingresar-el-tiempo)).
5. Escribe la **descripción**. Si quieres, haz clic en **Agregar nota interna** para una anotación que el cliente no ve.
6. **Facturable** aparece solo para consulta: el registro nuevo es facturable, y quienes deciden si se cobra al cliente son los revisores del asunto (el socio responsable, el revisor del asunto y los otros revisores) al revisar las horas del asunto, no en el formulario. Lo mismo vale para el profesional a cuyo nombre se facturan las horas: quien trabajó, salvo que un revisor del asunto lo cambie.
7. Haz clic en **Guardar registro**.

La pantalla lo confirma al instante (por ejemplo, "Registro guardado: 1:30 en 100/0001 · Consultoría") y limpia el formulario, conservando el profesional y la fecha, para que registres el siguiente enseguida.

## Cronómetros

El **cronómetro** de la barra superior mide el tiempo de una tarea mientras trabajas. Ábrelo para iniciar un nuevo cronómetro (con un título, si quieres), pausar o reanudar uno, guardarlo como registro o eliminarlo. Puedes tener hasta 20 cronómetros; solo uno corre a la vez, así que iniciar uno pausa el que estaba en marcha.

Los cronómetros se guardan en LegalDesk, no en el navegador: un cronómetro sigue contando si cierras la pestaña o la computadora, y ves los mismos cronómetros en otra computadora o en el celular.

- **Atajos:** **Alt+Shift+T** inicia o pausa tu último cronómetro (o inicia uno nuevo), y **Alt+Shift+S** lo guarda como registro.
- **Guardar como registro** abre el formulario con el asunto, la actividad, la descripción y el tiempo del cronómetro. El minuto iniciado cuenta, y el tiempo se redondea hacia arriba en la unidad de tiempo del estudio, como en cualquier registro. El registro sigue todas las reglas de un registro nuevo; una vez guardado, el cronómetro desaparece. Si no se puede guardar, el cronómetro sigue.
- **Un cronómetro que pasó la medianoche** registra el tiempo en el día en que empezó; el formulario lo avisa, y puedes cambiar la fecha.
- **Tiempo fuera:** si un cronómetro está en marcha y vuelves después de algunos minutos sin usar LegalDesk en este navegador (10, por defecto), te pregunta qué hacer con ese tiempo: mantenerlo, descartarlo o moverlo a un nuevo cronómetro en pausa.
- Un cronómetro en marcha hace más de 10 horas muestra un aviso, por si quedó encendido por error; LegalDesk nunca detiene un cronómetro por su cuenta.

## Encontrar el asunto

Al hacer clic en el campo **Asunto**, antes de escribir, aparecen hasta tres grupos de hasta 10 asuntos:

- **Recientes**: los asuntos en los que el profesional registró horas en los últimos 60 días, del más reciente al más antiguo.
- **Favoritos**: los asuntos que marcó con la estrella (☆). Haz clic en la estrella de cualquier asunto de la lista para marcarlo o desmarcarlo; cada profesional tiene hasta 100 favoritos. La estrella solo aparece cuando las horas son de un profesional registrado.
- **Mis asuntos**: los asuntos en los que es socio responsable, revisor, solicitante u originador.

Los grupos son **del profesional cuyas horas estás registrando**: una secretaria que registra para un socio ve los recientes y favoritos del socio, no los suyos.

En el mismo campo puedes escribir:

| Escribes                                 | Encuentra                                                                                           |
| ---------------------------------------- | --------------------------------------------------------------------------------------------------- |
| `1023/7`, `1023-7` o `1023.7`            | el asunto 7 del cliente 1023, en primer lugar                                                       |
| `1023/`                                  | los asuntos del cliente 1023 (el cliente queda como filtro en el campo)                             |
| un CNPJ (con o sin puntuación) o su raíz | los asuntos de los clientes con ese CNPJ; la raíz trae todas las sucursales                         |
| un CPF (con o sin puntuación)            | los asuntos de los clientes con ese CPF                                                             |
| palabras, como `avila trab`              | asuntos en los que cada palabra empieza una palabra del título, del número o del nombre del cliente |

No importan los acentos ni las mayúsculas, y se ignoran palabras como "de", "la" y "y". La búsqueda encuentra el **comienzo** de las palabras: `trab` encuentra "Trabalhista", pero `balhista` no. Primero aparecen los recientes y favoritos, luego los asuntos en curso y los que tienen las palabras en el título.

Si aparece **Muchos resultados**, escribe otra palabra o elige uno de los clientes en **Clientes encontrados** (**Ver asuntos de …**). Para quitar el filtro de cliente, haz clic en la **×** a su lado o usa Retroceso.

Los asuntos con **registros bloqueados** o **cerrados** antes de la fecha del registro aparecen en la lista, pero no se pueden elegir, y la lista dice por qué. Los asuntos inactivos no aparecen. La búsqueda por número de expediente llegará con el módulo de Expedientes.

Usa las flechas para recorrer la lista, **Enter** para elegir y **Esc** para cerrar.

## Cómo ingresar el tiempo

| Escribes         | Significa                                                |
| ---------------- | -------------------------------------------------------- |
| `1:30` o `01:30` | 1 hora y 30 minutos                                      |
| `1,5` o `1.5`    | una hora y media                                         |
| `1h30`, `1h`     | horas, con o sin minutos                                 |
| `90m` o `90min`  | 90 minutos                                               |
| `2`              | 2 horas (un número solo son horas, como en LegalDesk 12) |

El tiempo se **redondea hacia arriba** en múltiplos de la **unidad de tiempo** del estudio, **10 minutos** por defecto: `1:01` pasa a `1:10` (con 6 minutos, a `1:06`). El administrador la define en **Administración › Configuración**. El formulario muestra el valor redondeado junto al campo antes de guardar (por ejemplo, "= 1:10").

## Sugerencias de descripción

Mientras escribes la descripción de un registro nuevo, LegalDesk sugiere las descripciones que **tú** escribiste en el mismo asunto en los últimos 180 días y que empiezan con lo que escribiste (sin distinguir mayúsculas ni acentos), de la más reciente a la más antigua; la sugerencia aparece debajo del campo. **Tab** la acepta, **Alt+↓** muestra la siguiente y **Esc** las oculta. Solo se sugieren tus propias descripciones, nunca las de colegas.

Al elegir un **tipo de actividad** con **descripción predeterminada** (definida por los administradores en Tipos de actividad), completa una descripción vacía, o reemplaza la predeterminada del tipo anterior si no la cambiaste.

## Reglas

- **Sin fechas futuras:** solo se registran horas de hoy o de días anteriores. La excepción son los asuntos del **cliente de tiempo complementario** (el cliente interno del estudio, definido en **Administración › Configuración**), que aceptan fechas futuras, por ejemplo para vacaciones programadas; el formulario avisa cuando el asunto elegido es suyo.
- **Hasta 24 horas por día** para cada profesional, sumando todos los registros del día. Cada registro tiene más de cero y como máximo 24 horas.
- **Límite de horas por día de la categoría:** si la categoría del profesional tiene un límite (por ejemplo, 6 horas para pasantes), el total del día no puede superarlo. Vale la categoría del profesional **en el mes del registro**, no la de hoy. Los perfiles con la excepción **Puede superar el límite diario de la categoría** (Administrador y Faturista, de inicio) no están sujetos a él; nadie supera las 24 horas. Editar un registro sin aumentar el tiempo del día siempre se acepta.
- **Los asuntos con registros bloqueados** no aceptan horas: aparecen en la búsqueda, pero no se pueden elegir, y se muestra el motivo. Pide a quien lleva el asunto que lo desbloquee.
- **Los asuntos cerrados** aceptan horas solo hasta la fecha de cierre; el formulario avisa y limita la fecha. Los perfiles con la excepción **Puede registrar en un asunto cerrado** (Administrador y Faturista, de inicio) no están sujetos a esto. Un asunto cerrado sin fecha de cierre sigue aceptando horas, como en LegalDesk 12. Por eso, **Duplicar para hoy** no está disponible en registros de un asunto cerrado antes de hoy.
- La **descripción** es obligatoria (hasta 4.000 caracteres); la nota interna admite hasta 2.000.
- El **tipo de actividad** debe estar activo.
- **Asunto sin acuerdo de facturación:** si ningún acuerdo de facturación cubre los honorarios del asunto en el mes del registro, se guarda igual, pero la pantalla avisa que no se facturará hasta que un acuerdo lo cubra, y facturación recibe un pendiente (consulta la guía de Acuerdos de facturación).

## Cierre de horas

El estudio puede cerrar los días pasados para registrar horas (en **Administración › Configuración**, **Cierre de horas**). Cuando un día está cerrado, **nadie registra, cambia, mueve ni elimina** sus horas: un registro de un día cerrado no se puede editar ni eliminar, y un registro abierto no se puede mover a un día cerrado. En la **Hoja de tiempo**, un aviso muestra hasta qué día están cerrados los registros y cuándo cierra el próximo período, por ejemplo: _El período del 01/11 al 30/11 cierra el 02/12 a las 12:00._ El formulario no acepta fechas cerradas, y **Editar** y **Eliminar** no están disponibles en esos registros, con el motivo **período cerrado**.

Los tipos de cierre, que pueden estar activos a la vez (un día queda cerrado cuando cualquiera de ellos lo cerró):

| Cierre                   | Cuándo cierra el período                                                                                                                                                                   |
| ------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Mensual**              | Cada mes, después de su último día más la tolerancia. Con 2 días hábiles a las 12:00, noviembre cierra el 02/12 a las 12:00.                                                               |
| **Quincenal**            | Los días 1 al 15 y 16 a fin de mes, cada quincena con la tolerancia.                                                                                                                       |
| **El día**               | Períodos que terminan un día del mes, por ejemplo 25: del 26/10 al 25/11. En meses más cortos, el último día.                                                                              |
| **Semanal**              | Semanas que empiezan el día elegido; con lunes, de lunes a domingo. La semana cierra ese día (con tolerancia 0), por ejemplo el lunes a las 12:00, o esa cantidad de días hábiles después. |
| **Móvil (días hábiles)** | Un día cierra cuando queda esa cantidad de días hábiles en el pasado: con 3, un miércoles ya no se registra el viernes anterior.                                                           |

La **tolerancia** se cuenta en **días hábiles** (de lunes a viernes, menos los feriados del estudio) después del último día del período, hasta la hora indicada; sin hora, hasta el final del día. Con tolerancia 0, el período cierra al final de su último día (el aviso muestra, por ejemplo, _30/11, fin del día_). Por eso, un feriado dentro de la tolerancia atrasa el cierre: si el 1 de enero es feriado un viernes, la segunda quincena de diciembre con 1 día hábil de tolerancia cierra recién el lunes 04/01.

**Cada oficina tiene sus días hábiles.** Los días de un profesional se cuentan en el calendario de la **oficina** en la que estaba ese mes (la oficina de su período en el registro de profesionales): los feriados de todo el estudio, los nacionales, los del estado y del municipio de la oficina y los de la propia oficina. Así, el mismo período puede cerrar un día en São Paulo y otro en Río de Janeiro, y un feriado estatal de São Paulo solo atrasa el cierre de quienes están allí. Quien no tiene oficina ese mes usa los feriados de todo el estudio y los nacionales. El aviso del Timesheet dice qué calendario vale para ti o, mientras registras horas de otro profesional, para él. El plazo para corregir registros rechazados, los desbloqueos y las ventanas de reclasificación siguen la misma regla.

Los perfiles con la excepción **Puede registrar en un período cerrado** (Administrador y Faturista, por defecto) no se ven afectados; el aviso se lo indica. La revisión de las horas por los revisores del asunto (tiempo facturable, facturable, descripción, profesional facturado) tampoco depende del cierre: no cambia lo que registró el profesional. Para registrar o reclasificar en un período cerrado sin esa excepción, pide un **desbloqueo** o una **ventana de reclasificación** (abajo).

## Desbloqueos y reclasificaciones

En **Tiempo › Desbloqueos y reclasificaciones**, quien tiene los permisos **Desbloquear períodos cerrados de la hoja de tiempo** o **Abrir ventanas de reclasificación de horas** (Sócio revisor, Faturista y Administrador, por defecto) abre excepciones al cierre, siempre con **plazo** y **motivo**:

- **Desbloqueo de período:** reabre los días elegidos (por ejemplo, todo noviembre) de **un profesional** hasta la fecha y hora indicadas, como máximo 30 días adelante (en el horario del estudio). Solo se pueden elegir días ya cerrados, hasta 92 días por desbloqueo, y nadie desbloquea sus propios días sin el permiso **Desbloquear tus propios períodos cerrados** (por defecto, solo el Administrador). Mientras dure, registra, cambia y elimina horas en esos días como si estuvieran abiertos; la Hoja de tiempo deja de marcarlos como cerrados, y el aviso del cierre indica qué días están desbloqueados y hasta cuándo.
- **Ventana de reclasificación:** permite **mover** registros de días cerrados a otro **asunto** o **tipo de actividad**, o corregir la **descripción**, la **nota** y si es **facturable**, hasta el plazo. La **fecha**, el **tiempo** y el profesional **nunca** cambian, y nada se puede eliminar con ella. Puede valer para todos o solo para los usuarios indicados (nombres de acceso separados por comas; cada uno debe haber entrado antes a LegalDesk), y limitarse a un cliente, un asunto, un profesional y un rango de fechas de los registros.

Los **responsables** de un grupo de trabajo que se usa para el registro de horas también desbloquean los días de los **integrantes** del grupo, aunque no tengan el permiso, cuando el grupo les da el derecho de **modificar** sus horas y su perfil tiene **Desbloquear períodos cerrados de los integrantes del equipo** (Sócio revisor, Gerente jurídico y Coordenador, por defecto); nunca los de otros responsables, ni los de quien es responsable de ellos en otro grupo; el enlace **Desbloquear días del equipo**, al final de la Hoja de tiempo, lleva hasta aquí.

Cada lista muestra las excepciones **Vigentes** y las **Terminadas**. **Terminar** cierra una excepción antes del plazo, con confirmación en la misma fila; sigue en la lista, con quién la terminó y cuándo. Cada registro guardado mediante un desbloqueo, una ventana o la excepción **Puede registrar en un período cerrado** queda registrado con quién lo guardó, cuándo, qué excepción y su motivo.

## Aprobación de horas

Los registros pasan por una **aprobación**: cada uno queda **Pendiente**, **Aprobado** o **Rechazado**, y la hoja de tiempo lo muestra en la columna **Aprobación**. Todo registro nuevo empieza pendiente.

**Quién aprueba:** los **responsables** de un grupo de trabajo activo usado para la hoja de tiempo aprueban las horas de los **integrantes** del grupo, en los días en que ambos estaban en el grupo (quien entró hoy como responsable no aprueba días anteriores). Un responsable aprueba a otro responsable solo cuando el grupo marca **Los responsables se ven entre sí** y da **Modificar** en los derechos entre responsables, o cuando ese otro también es **integrante** del grupo (consulta la guía de [Grupos de trabajo](/work-groups)); los integrantes no aprueban a nadie. Los perfiles con el permiso **Aprobar y rechazar las horas de cualquier profesional, incluidas las tuyas (y ver las horas de todos)** (el socio revisor y el Administrador, por defecto) aprueban y ven las horas de todos. Para aprobar como responsable, tu perfil también necesita los permisos **Aprobar las horas del equipo** y **Rechazar las horas del equipo** (Sócio revisor, Gerente jurídico y Coordenador, por defecto): liderar el grupo dice de quién son las horas, el perfil dice qué puedes hacer. Sin ellos ves las horas del equipo, pero los botones aparecen deshabilitados con el motivo. Sin ese permiso, **nadie aprueba sus propias horas**.

En [Tiempo › Aprobación de horas](/time-entries/review) ves los registros que puedes aprobar en un **período** (de como máximo un año; la pantalla abre desde el primer día del mes pasado hasta hoy), filtras por profesional y por asunto, y cambias entre **Pendientes**, **Rechazados** y **Aprobados**, cada pestaña con su cantidad. Marca los registros (o todos los de la página) y usa **Aprobar** o **Rechazar**; en el menú **Acciones** de cada fila también están **Deshacer** y el **Historial** de la aprobación. Si algún registro no se puede revisar (por ejemplo, porque el profesional lo modificó mientras tanto), la pantalla dice cuántos y por qué, y los demás se revisan.

- **Aprobar** bloquea el registro: el profesional ya no lo modifica ni lo elimina. Para corregirlo, el revisor usa **Deshacer** y el registro vuelve a pendiente. Aprobar no bloquea la facturación: los revisores del asunto todavía pueden ajustar el tiempo facturable, si es facturable y la descripción que lee el cliente.
- **Rechazar** pide al menos un **motivo** de la lista del estudio y, si quieres, una nota. El profesional recibe un aviso en la campana y por correo (puede desactivar el correo en **Preferencias › Notificaciones**).
- La aprobación **no depende del cierre de horas**: aprobar, rechazar y deshacer valen también en períodos cerrados, porque no cambian lo registrado.
- Los registros **facturados**, **castigados**, **revisados por facturación** o en una **prefactura** no cambian de aprobación.

**Registro rechazado:** en la hoja de tiempo muestra los motivos, la nota y el plazo **Corregir hasta**. Dentro de ese plazo tú (o quien registra por ti) puedes corregir o eliminar el registro **aunque su día ya esté cerrado por el cierre**; el plazo abre solo el día del propio registro, sin permitir moverlo a otro día cerrado. Ese plazo es del profesional (y de quien registra por él), no de quien lo rechazó: el revisor no lo usa para modificar o eliminar el registro en un día cerrado. Al guardarlo, el registro **vuelve a revisión** (pendiente, marcado como **Reenviado**), con la **Respuesta** que escribas, si quieres. Pasado el plazo, rigen las reglas del cierre, como para cualquier registro.

**Respuestas del profesional:** el profesional que no está de acuerdo con un rechazo responde guardando el registro con una **Respuesta**; eso lo reenvía, y vuelve a quedar pendiente para que lo apruebes o lo rechaces de nuevo. El botón **Con respuesta** (también en **Más filtros**) muestra solo los pendientes reenviados con una respuesta, y dice cuántos hay en el período. La respuesta aparece en la fila del registro, con los motivos del rechazo anterior. Los rechazos que en el sistema anterior tenían una justificación esperando tu decisión llegaron así: pendientes, con la justificación como respuesta.

El plazo es de **2 días hábiles** después del día del rechazo por defecto (el estudio lo cambia en **Administración › Configuración**, **Días para corregir rechazados**; con 0, vale hasta el fin del día del rechazo). Cuenta días hábiles del estudio: un registro rechazado un jueves, con 2 días hábiles, se puede corregir hasta el fin del lunes siguiente.

## Quién registra para quién

Cada usuario registra horas para **su propio profesional** y ve sus registros (y los de su equipo, si es responsable en un grupo de trabajo; mira abajo). Para eso, un administrador debe ingresar el usuario de acceso en la ficha del profesional; mientras tanto, la pantalla explica que todavía no puedes registrar horas.

Lo demás que puedes hacer depende de tu **perfil activo** (arriba a la derecha; mira la guía de Perfiles):

- **Registrar y corregir horas de otros profesionales** (Secretariado, Faturista, Administrador): buscas el profesional por nombre o sigla en el formulario y filtras la Hoja de tiempo por profesional (por defecto, el tuyo). Al registrar para alguien, el formulario sigue los días cerrados y los desbloqueos de **ese profesional**. Además de tus horas y las de tu equipo, ves **las horas que tú registraste** para otros; el resto de las horas de un socio, por ejemplo, solo aparece para quien tiene **Ver las horas de todos los profesionales** o lo lidera en un grupo de trabajo. En las horas traídas de LegalDesk 12, cuenta quién las ingresó allí, por nombre de usuario.
- **Ver las horas de todos los profesionales** (Sócio revisor, Faturista, Administrador): filtras la Hoja de tiempo por profesional.

### Grupos de trabajo: tu equipo

Sin esos permisos, los [grupos de trabajo](/work-groups) indican para quién más registras y ves horas. Si eres **responsable** en un grupo activo que se usa para el **Registro de horas**:

- en los días en que tú y el integrante estaban en el grupo, **ves** sus horas (y las de los otros responsables, si el grupo tiene **Los responsables se ven entre sí**);
- **registras**, **modificas** o **eliminas** sus horas según los derechos del grupo: por ejemplo, un grupo con Registrar y Modificar te deja ingresar y corregir las horas del integrante, pero no eliminarlas;
- en el formulario, **Profesional** busca entre tú y tu equipo; en la Hoja de tiempo, **Mi equipo** muestra tus horas y las del equipo juntas, y el filtro por profesional busca entre ellos.

Los derechos valen solo en grupos que se usan para el registro de horas: un grupo solo de agenda no da acceso a las horas. Los integrantes no registran por nadie. Para registrar, además del grupo, tu perfil necesita los permisos **Registrar sus propias horas** y **Registrar y modificar las horas del equipo** (Sócio revisor, Gerente jurídico, Coordenador y Secretariado, por defecto). Un grupo inactivado deja de valer al instante, y un responsable inactivo deja de actuar por el equipo. Quien entra hoy como responsable no tiene acceso a las horas de días anteriores; cuando un integrante sale del grupo, el responsable conserva sus horas hasta el día anterior a la salida (el día de la salida ya no cuenta).

El Inicio sigue la misma regla: tus indicadores de horas cuentan las horas que la Hoja de tiempo te muestra.

## La semana

La Hoja de tiempo muestra una semana por vez, de lunes a domingo. Usa **Semana anterior**, **Esta semana** y **Semana siguiente**. Cada día muestra el total registrado (hoy aparece destacado); haz clic en un día para ver solo sus registros, y otra vez para volver a la semana. Sobre la lista aparecen el **total de la semana**, también en horas decimales (por ejemplo, 1:30 = 1,50 h, siempre con dos decimales, redondeadas a partir del total en minutos), y, para quien puede verlo, el total **facturable**.

## Cuadrícula semanal

**Cuadrícula** (junto a **Lista**, cuando ves la semana de un profesional) muestra la semana como una tabla: una fila por asunto (tus **asuntos favoritos** primero, con estrella, luego los asuntos con horas en la semana, luego los que agregues con **Agregar asunto**) y una columna por día, con el total del día y su meta de horas arriba. Cada celda es el tiempo registrado en ese asunto y día.

- Escribe un tiempo en una celda vacía (1:30, 1,5, 90m) y pulsa **Enter**: debajo de la cuadrícula, elige el **tipo de actividad** y escribe la **descripción**, y guarda. El tiempo se redondea hacia arriba a la unidad de tiempo del estudio, como en cualquier registro.
- En una celda con un registro, escribir otro tiempo cambia el tiempo de ese registro. En una celda con varios registros, **Enter** los lista, con un enlace para editarlos en la lista.
- Cuando el asunto tiene e-billing, el registro nuevo pide también los **códigos de e-billing**. El tipo de actividad empieza con el último que usaste.
- Las **flechas** mueven entre celdas, **Ctrl+D** copia los registros de la celda al día siguiente, **Esc** deshace lo escrito.
- No se puede escribir en una celda de un día futuro o cerrado, de un asunto con registros bloqueados, de un registro bloqueado, o de un día con varios registros en el asunto (edítalos en la lista); el motivo aparece debajo de la cuadrícula cuando la celda está seleccionada. Mientras la semana carga, o cuando tiene más registros de los que muestra la cuadrícula, no se puede escribir.

## Calendario mensual

**Mes** (junto a **Lista** y **Cuadrícula**) muestra el mes de un profesional como un calendario. Cada día muestra el tiempo registrado y una barra con cuánto de la **meta de horas** del día cubre (las horas por día de la ficha del profesional, menos las horas libres de un feriado de medio día): roja bajo 26%, amarilla bajo 76%, verde hasta 100%, azul arriba. Los fines de semana y feriados no tienen meta; un feriado muestra su nombre. Un ícono indica la aprobación del día: aprobado, pendiente o con un registro rechazado. Haz clic en un día para abrir la hoja de tiempo en él; las flechas van al mes anterior o al siguiente.

## Tiempo trabajado y tiempo facturable

Cada registro tiene dos tiempos:

- el **tiempo trabajado**, que el profesional registró. Solo él (o quien registra por él) lo cambia; los límites del día (24 horas y el límite diario de la categoría) y las metas de horas cuentan este tiempo;
- el **tiempo facturable**, que es lo que se cobrará al cliente. **Sigue el tiempo trabajado**: cuando el profesional corrige el tiempo, el tiempo facturable cambia con él.

Cuando un revisor define el tiempo facturable (por ejemplo, en LegalDesk 12, antes de la migración), **queda como se definió**, aunque el tiempo trabajado o la fecha cambien después (si el registro se **mueve a otro asunto**, vuelve a seguir el tiempo trabajado, porque la decisión era sobre la facturación del asunto anterior), y puede ser **mayor** que el tiempo trabajado (el estudio puede cobrar un mínimo, por ejemplo): la lista muestra _por encima de lo trabajado_. El tiempo facturable va de cero a 24 horas y no se vuelve a redondear si cambia la unidad de tiempo del estudio.

El total **facturable** sobre la lista es la suma del tiempo facturable de los registros facturables; el indicador **Horas no facturadas** del Inicio también suma el tiempo facturable. **Cómo se facturan las horas** depende del perfil. Quien tiene el permiso **Ver cómo se facturan las horas** (Sócio revisor, Faturista y Administrador de faturamento, por defecto) ve el tiempo facturable, el profesional facturado, la situación de facturación (facturado, castigado, en una prefactura) y el total facturable, y filtra, ordena y exporta por ellos. Con **Ver el tiempo facturable de tus propias horas**, el profesional ve solo el tiempo facturable de sus propios registros; el estudio decide en qué perfiles marcarlo. Los demás ven el tiempo trabajado y si el registro es **facturable**; un registro que ya no se puede cambiar aparece bloqueado, sin decir qué etapa de la facturación lo bloqueó. No se acepta filtrar ni ordenar por esos datos sin el permiso, y la exportación no trae esas columnas. Nadie cambia el tiempo facturable en el formulario del registro.

**Todo el período:** el widget **Horas no facturadas** del Inicio abre la Hoja de tiempo con todas las fechas, no una semana. El título dice **Todo el período**, el **Total** es el de toda la lista filtrada y los días de la semana no aparecen. **Esta semana** vuelve a la vista por semana.

## Editar, duplicar y eliminar

En el menú **Acciones** de cada registro:

- **Editar** abre el registro en el formulario.
- **Duplicar para hoy** crea una copia con la fecha de hoy, útil para trabajos que se repiten. La copia es un registro nuevo: su tiempo se redondea en la unidad de tiempo actual del estudio. Editar un registro sin volver a escribir el tiempo nunca cambia el tiempo guardado.
- **Copiar a otros días…** copia el registro a **una fecha** o lo **repite** en varios días: elige el primer y el último día (hasta 62 días a la vez) y, si quieres, solo algunos días de la semana (todos los lunes, por ejemplo). Solo los **días hábiles** del calendario de tu oficina reciben copia: los fines de semana y los feriados del estudio quedan fuera (los medios días cuentan), salvo que marques **Incluir fines de semana y feriados**, para una guardia por ejemplo. El día del registro original no se copia de nuevo.
- **Eliminar** pide confirmación en la misma fila.

- **Copiar a otros asuntos…** copia el registro, en el mismo día, a varios asuntos a la vez (hasta 50), como una reunión que sirvió a varios asuntos. Cada fila puede tener su tiempo y su descripción; **Dividir el tiempo en partes iguales** reparte el tiempo del registro entre las copias, cada parte redondeada hacia arriba a la unidad de tiempo (el total puede crecer un poco); el registro original sigue con su tiempo. Cada copia lleva los **códigos de e-billing** de su asunto: para un asunto de otro cliente, el formulario los pide cuando ese asunto los exige; para un asunto del mismo cliente se mantienen los del registro. Las filas copiadas salen de la lista; las demás quedan con el motivo, para corregir y copiar de nuevo.

**Copiar semana anterior** (arriba de la lista, en la vista de la semana) copia cada registro de la semana anterior al mismo día de la semana que estás viendo, para ti o para el profesional que estás viendo, si puedes registrar sus horas.

Cada copia es un registro nuevo y sigue todas las reglas de un registro nuevo (días futuros, cierre de horas, asuntos cerrados o bloqueados, 24 horas y el límite diario). Cada día se guarda por separado: los que pasan se crean, y el cuadro de resultado lista los que no, con el motivo, para que elijas otra fecha e **Intentes de nuevo**. Por ejemplo, un día que es feriado en la semana de destino vuelve con "no es día hábil". Los días futuros no se copian: el cuadro dice cuántos quedaron fuera, y la ventana de copia solo acepta fechas hasta hoy. Las copias muestran la etiqueta **Copiado** y se encuentran con el filtro **Copiado**; la exportación tiene la columna **Copiado**.

Los registros **facturados**, **castigados**, **revisados** o **en una prefactura** muestran la etiqueta **Bloqueado** y no se pueden editar ni eliminar (el menú indica el motivo). Esto vale también para los registros traídos del sistema anterior en esas situaciones. Los registros migrados sin descripción necesitan una antes de volver a guardarse.

## Códigos LEDES

Cuando el asunto es de un cliente que **usa facturación electrónica LEDES**, **Registrar horas** muestra una sección con **Fase (LEDES)**, **Tarea (LEDES)** y **Actividad (LEDES)**: escribe parte del código o del nombre y elige de la lista. Elegir la tarea completa su fase. Los códigos que exige el cliente son obligatorios y deben estar activos en el conjunto de códigos del cliente. Se copian en el registro y no cambian después, aunque cambie el conjunto. La columna **LEDES** del Timesheet muestra la tarea y la actividad. Los conjuntos de códigos los registra el administrador de facturación.

## Tipos de actividad (administradores)

En [Administración › Tipos de actividad](/time-entries/activity-types), agrega los tipos que clasifican cada registro (por ejemplo, Consultoría, Audiencia, Reunión). Edita el nombre en la misma lista. Un tipo **inactivo** ya no puede elegirse, pero los registros que ya lo usan lo conservan. No se eliminan. Sin ningún tipo activo, nadie puede registrar horas. Un tipo puede tener una **descripción predeterminada**, que completa la descripción vacía de un registro nuevo cuando se elige el tipo. Marca **No factura tiempo** en un tipo que nunca se cobra (cortesía, tiempo interno): cuando un revisor le da ese tipo a un registro en la prefactura, su tiempo facturable pasa a 0 y el registro no factura nada, como en LegalDesk 12. El tiempo trabajado no cambia, y el tiempo facturable de ese registro solo se vuelve a cambiar después de cambiar el tipo.

Marca **No ajustar al editar el total** en un tipo cuyo tiempo el cliente sigue y espera ver tal como se registró (por ejemplo, reuniones con el cliente; en LegalDesk 12, "Participação do cliente"). Cuando un revisor ajusta el total de un asunto, de un profesional o de la prefactura, los registros de ese tipo mantienen su tiempo y la diferencia se reparte entre los demás registros. La lista muestra la etiqueta _No se ajusta en el total_ y el filtro avanzado encuentra esos tipos.

## Vacaciones

En [Tiempo › Vacaciones](/time-entries/vacations), programa las vacaciones una vez, del primer al último día (hasta 62 días). Cada **día hábil** del calendario de tu oficina en el período se convierte en un registro en el **asunto de vacaciones** del estudio, con las horas por día de tu ficha (un feriado de medio día da solo las horas restantes), o con el tiempo por día que indiques. Los fines de semana y feriados no reciben nada; un día que ya tiene horas en el cliente interno del estudio queda como está. Los registros **no son facturables**: el tiempo de vacaciones nunca se cobra a un cliente, y cambiar o cancelar las vacaciones no lo modifica. Por lo demás, son como cualquier otro: cuentan para tu meta de horas (así que no hay recordatorio de horas faltantes esos días), pasan por la aprobación y pueden ser futuros.

**Cambiar fechas** elimina los registros de los días que salen de las vacaciones y crea los de los días que entran; **Cancelar vacaciones** los elimina todos. Un registro que ya no puede cambiar (aprobado, en período cerrado, facturado) queda, y la página lo muestra. El administrador define el asunto de vacaciones y su tipo de actividad en Configuración. Guardar de nuevo crea los días que aún no tienen registro (por ejemplo, un día rechazado antes); un día cuyo registro eliminaste a propósito no vuelve. Dos vacaciones del mismo profesional no pueden compartir días.

**Vacaciones de otro profesional:** quien registra horas por otros elige cualquier profesional en **Profesional**; el líder de un grupo de trabajo con la finalidad vacaciones (o registro de horas) que puede editar las horas del equipo elige a los miembros del grupo. Vacío, la página muestra las tuyas.

**Sin registro de profesional:** las vacaciones son de un profesional. Si no tienes registro y no registras horas por otros, la página te avisa que necesitas uno: pide a un administrador que cree el tuyo en Tiempo › Profesionales. Si registras horas por otros, elige el profesional en **Profesional**; hasta que lo elijas, **Programar vacaciones** queda desactivado.

## Motivos de rechazo (administradores)

En [Administración › Motivos de rechazo](/time-entries/rejection-reasons), quienes pueden cambiar la configuración del estudio registran los motivos que los revisores eligen al rechazar horas (por ejemplo, _Descripción insuficiente_ o _Asunto equivocado_). Edita el nombre en la propia lista. Un motivo **inactivo** ya no aparece para los revisores, pero queda en los rechazos anteriores. No hay eliminación. Sin ningún motivo activo, no se pueden rechazar horas.

## Ordenar, filtrar y exportar

- **Ordenar:** haz clic en el título de una columna para ordenar de forma ascendente; vuelve a hacer clic para descendente y una vez más para volver al orden predeterminado. Con **Shift+clic**, la columna se suma como siguiente criterio (hasta tres) y un número junto a la flecha muestra el orden. Con el teclado: Tab hasta el título y Enter (Shift+Enter para sumar).
- **Filtro avanzado:** haz clic en **Filtro avanzado** y elige el campo, el operador (por ejemplo _contiene_, _es desde el_, _está entre_, _es_) y el valor. Con **Agregar condición** combinas varias: la lista muestra solo los registros que cumplen todas. En un campo con opciones, marca más de una para aceptar cualquiera. Luego haz clic en **Aplicar filtro**.
- Cada condición aparece como una etiqueta sobre la lista: haz clic en la × para quitarla, o en **Borrar filtros** para quitarlas todas.
- El orden y los filtros quedan en la dirección de la página. Guárdala en favoritos o envíala a un colega para abrir la misma lista.
- Recorre la lista con **Anterior** y **Siguiente**, en el pie; la posición (por ejemplo "51–100 de 230") muestra dónde estás, y **Por página** define cuántos registros tiene cada página. No hay salto a un número de página: para llegar a un registro, acota las fechas, filtra u ordena por la columna que conoces.
- **Exportar** genera un archivo CSV de la lista, con los filtros y el orden actuales, que se abre en Excel. Hasta 10.000 filas el archivo se descarga al instante; si hay más, LegalDesk pregunta si quieres exportar en segundo plano, prepara el archivo mientras sigues trabajando y te avisa en la campana cuando está listo. Los archivos están en [Mis exportaciones](/exports). El máximo es 1.000.000 de filas, lo que una planilla puede abrir.

Por ejemplo, los registros facturables de la semana de más de dos horas: _Facturable es igual a Sí_ y _Tiempo trabajado (minutos) es mayor que 120_. Los totales de la semana siguen los filtros. La lista de tipos de actividad también ordena y filtra así.

Quien ve cómo se facturan las horas también filtra, ordena y exporta por el **tiempo productivo** (cuando el estudio lo muestra) y por **Diferido hasta**: la fecha desde la que un registro dejado para una prefactura siguiente se vuelve a facturar.

En el filtro **Asunto**, escribe el código, el CNPJ del cliente o palabras del título o del cliente, como en el campo Asunto del formulario, y marca los asuntos que quieres ver.

## Revisión por asunto

En **Tiempo › Revisión por asunto**, el socio responsable, el revisor del asunto y los otros revisores de un asunto deciden **qué se factura** de las horas registradas en él. La pantalla lista los asuntos en los que tienes uno de esos roles y que tienen registros en el período, con el tiempo trabajado, el tiempo facturable y cuántos registros faltan por revisar.

**Dos tiempos.** Todo registro tiene su **tiempo trabajado**, que solo el profesional (o quien registra por él) cambia, y su **tiempo facturable**, lo que se cobra al cliente. El tiempo facturable sigue al trabajado hasta que un revisor lo cambia: puede recortarlo o aumentarlo (por ejemplo, para cobrar un mínimo), redondeado hacia arriba a la fracción de tiempo del estudio. **Volver a seguir el tiempo trabajado** deshace el ajuste. El tiempo trabajado nunca cambia por la revisión.

**Dos revisiones.** La **aprobación** (Aprobación de horas) dice si el registro está bien: asunto, actividad, fecha, tiempo y descripción. La **revisión por asunto** dice qué facturar: tiempo facturable, si es facturable y la descripción que lee el cliente. Ninguna espera a la otra: un registro aprobado todavía puede ajustar su tiempo facturable y marcarse como revisado, y un revisor del asunto también puede aprobar o rechazar.

**Qué bloquea qué.** Un registro **revisado** tiene bloqueados el tiempo facturable, si es facturable y la descripción; usa **Deshacer revisión** para cambiarlos. Si el profesional modifica el registro (cualquier cosa salvo la nota interna), vuelve a **Por revisar**, porque el revisor vio otros hechos. Los registros facturados, dados de baja o en prefactura no cambian. La revisión por asunto no depende del cierre de la hoja de tiempo: no cambia lo que registró el profesional.

**Tus propias horas.** Revisas tus propias horas solo en los asuntos que revisas (como socio responsable, revisor del asunto u otro revisor), aunque no seas socio. Nadie cambia a nombre de quién se facturan sus propias horas.

**Marcar todos como revisados** revisa de una vez, después de confirmar la cantidad, todos los registros por revisar del asunto en el período (hasta 2.000; elige un período más corto si hay más). Si el estudio lo exige, recortar el tiempo facturable por debajo del trabajado pide una **justificación**, que queda en el historial del registro.

En la lista de asuntos, elige el período (la pantalla abre en el último mes) y, si quieres, un **cliente**. Cuando revisas muchos asuntos y el período pasa de 31 días, la pantalla pide un cliente o un período más corto antes de listar.

Las pestañas **Por revisar**, **Revisados** y **Todos** muestran los asuntos con registros en esa situación en el período; el número de cada pestaña cuenta registros, no asuntos (cuando revisas muchos asuntos, las pestañas aparecen sin número hasta que eliges un cliente). Marca **Solo mis asuntos como socio responsable** para dejar fuera los asuntos en los que eres revisor del asunto u otro revisor. Al abrir los registros de un asunto, las mismas pestañas separan los registros por revisar de los revisados.

En los registros de un asunto también **apruebas**, **rechazas** (con los motivos) y **deshaces la aprobación**, como en la Aprobación de horas, y, en **Acciones**, **cambias el profesional facturado** (a nombre de quién se facturan las horas), si tu perfil lo permite. La fila muestra entonces, debajo de las iniciales de quien registró, el símbolo ⇄ y las iniciales del profesional facturado. Nadie aprueba sus propias horas sin el permiso de aprobar las horas de todos.

También en los registros de un asunto, si tu perfil lo permite: **Transferir a otro asunto** lleva los seleccionados a otro asunto (que acepte registros; el tiempo facturable vuelve a seguir el tiempo trabajado y los revisados vuelven a por revisar); **Editar la fecha** cambia el día de un registro; y **Registrar horas en este asunto** registra horas de cualquier profesional activo en este asunto. Los registros aprobados no cambian de asunto ni de fecha (deshaz antes la aprobación), y ambos cambios siguen el cierre de la hoja de tiempo: en un período cerrado, la transferencia pasa con un desbloqueo o una ventana de reclasificación que cubra el registro, y el cambio de fecha solo con un desbloqueo (la ventana no mueve registros de día).

**Tiempo productivo.** Si el estudio activa **Mostrar el tiempo productivo** (Administración › Configuración), la lista muestra también el **tiempo productivo**, el que cuentan los informes de productividad. Sigue el tiempo trabajado hasta que un revisor lo cambia: haz clic en él, escribe el tiempo (redondeado hacia arriba en la unidad de tiempo del estudio) y guarda, o usa **Volver a seguir el tiempo trabajado**. Va de cero hasta el tiempo trabajado, nunca más, como en LegalDesk 12; y no cambia el importe facturado, que sale del tiempo facturable. Si después el profesional baja el tiempo trabajado por debajo del tiempo productivo definido, el tiempo productivo vuelve a seguir el trabajado. Como el tiempo facturable, queda bloqueado en un registro revisado.

Las acciones dependen de los permisos de tu perfil (**Revisar horas por asunto**, **Editar tiempo facturable**, **Editar tiempo productivo**, **Editar la descripción en la revisión**, **Definir si las horas son facturables**); las que no permite aparecen deshabilitadas, con el motivo.

## Registros compartidos

Cuando otro profesional participó en el mismo trabajo (una audiencia, una reunión), comparte el registro con él: en el menú **Acciones** del registro, **Compartir con colegas…**, elige a los colegas y confirma. Solo los profesionales activos que ya usan el sistema reciben registros compartidos; no puedes compartir contigo mismo, y un registro va a hasta 20 colegas.

Cada colega recibe un aviso en la campana y responde en [Tiempo › Registros compartidos](/time-entries/shared):

- **Aceptar** crea su registro con el mismo asunto, tipo de actividad, día, tiempo y descripción, con todas las reglas de un registro nuevo. Nada cuenta como sus horas antes de aceptar. Se pueden aceptar hasta 50 a la vez.
- **Cambiar y aceptar** le deja cambiar el tiempo o la descripción antes; así su registro ya no sigue al tuyo.
- **Rechazar** guarda su respuesta, con un motivo si lo da; ves el estado de cada colega en tu registro.

Las pestañas separan los registros que te compartieron: **Pendientes** (esperando tu respuesta), **Aceptados**, **Rechazados** y **Retirados**: el colega dejó de compartirlo o eliminó su registro antes de tu respuesta, o tú eliminaste el registro que habías aceptado. Cada pestaña muestra cuántos hay.

Mientras el registro del colega esté pendiente de revisión y no lo haya cambiado, los cambios en el tiempo o la descripción del tuyo llegan al suyo (cada uno si lo dejaste marcado al compartir). Cuando cambie su registro, o se apruebe o rechace en la revisión, cada uno sigue por su lado. Eliminar tu registro retira los compartidos aún pendientes; los aceptados quedan. Los registros aceptados son facturables, como cualquier registro nuevo.

Los registros compartidos llegan a profesionales: la página y su opción del menú aparecen solo para quien tiene registro de profesional. Sin él, la página indica pedirlo a un administrador.

## Atajos de texto

En la descripción de un registro nuevo, escribe una abreviatura del estudio (como "ci") y pulsa **Tab** o **F9**: se convierte en el texto completo. Escribe las siglas de un profesional y pulsa **F8**: se convierten en su nombre. Debajo del campo, LegalDesk dice qué escribirá Tab; mayúsculas y acentos no importan. Una abreviatura sin atajo se avisa y no cambia nada.

## Atajos de texto (administradores)

En [Administración › Atajos de texto](/time-entries/narrative-shortcuts), registra la abreviatura (una palabra) y su texto completo. Solo un atajo **activo** puede usar una abreviatura; uno **inactivo** ya no se expande. No se elimina nada.

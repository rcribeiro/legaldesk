# Grupos de trabajo

Un **grupo de trabajo** reúne a profesionales del estudio para indicar quién registra, modifica, elimina y ve las horas de quién. Cada profesional del grupo es **Responsable** o **Integrante**: los responsables actúan por los integrantes (y, si el grupo lo permite, entre sí); los integrantes no actúan por nadie. Un profesional puede estar en varios grupos. Por ejemplo, la asistente es responsable y el socio es integrante: ella registra las horas de él.

Los grupos están en [Administración › Grupos de trabajo](/work-groups). Todos los usuarios los consultan; agregar y modificar requiere un perfil con el permiso **Registrar grupos de trabajo** (por defecto, solo el **Administrador**).

## Crear un grupo

1. Haz clic en **Nuevo grupo**.
2. Ingresa el **nombre**. No puede haber dos grupos con el mismo nombre (mayúsculas y minúsculas no cuentan).
3. Marca para qué **se usa** el grupo: Registro de horas, Gastos, Agenda, Control de plazos, Aprobación de vacaciones, RR. HH. y Equipo jurídico (indicadores). Marca al menos uno.
4. En **Derechos sobre los integrantes**, marca lo que los responsables pueden hacer con los registros de los integrantes: **Registrar**, **Modificar** y **Eliminar**. Los responsables siempre **ven** los registros de los integrantes.
5. En **Derechos entre responsables**, marca **Los responsables se ven entre sí** para que vean los registros de los otros responsables y, si quieres, elige lo que uno puede hacer con los registros de otro. Sin esa opción, un responsable no actúa por otro.
6. En **Integrantes**, busca al profesional por nombre o sigla y elige la **función** (Responsable o Integrante). Solo se pueden agregar profesionales activos.
7. Haz clic en **Guardar**: la pantalla lo confirma y vuelve a la lista.

## Los derechos valen solo para lo que se usa el grupo

Los derechos de un responsable sobre los integrantes valen **solo en las áreas marcadas en el grupo**. Un grupo solo de agenda no le permite registrar, modificar ni eliminar las horas de los integrantes; para eso, el grupo tiene que usarse para el registro de horas. En LegalDesk 12, los derechos sobre los integrantes valían en cualquier grupo, aunque no fuera de horas; aquí no, para que nadie tenga acceso a las horas de otra persona sin que el estudio lo haya decidido.

## Lo que los grupos cambian en la Hoja de tiempo

En un grupo activo que se usa para el **Registro de horas**, cada responsable ve las horas de los integrantes, de los días en que ambos estaban en el grupo, y las registra, modifica o elimina según los derechos del grupo; en la Hoja de tiempo, elige entre sí mismo y su equipo y usa el filtro **Mi equipo**. Los responsables también **desbloquean** los días cerrados de los integrantes cuando pueden modificar sus horas (no los de otros responsables, ni los de quien es responsable de ellos). **Ver las horas de todos los profesionales** sigue valiendo para cualquier profesional, con o sin grupo; **Registrar y corregir horas de otros profesionales** registra para cualquiera, pero muestra solo las horas que esa persona registró: para que una secretaria vea todas las horas del socio al que asiste, ponla como responsable en un grupo en el que él sea integrante. Mira la guía de la [Hoja de tiempo](/time-entries).

**El grupo dice de quién; el perfil dice qué.** Liderar un grupo deja al responsable **ver** las horas del equipo. Para **aprobar**, **rechazar**, **registrar o corregir** y **desbloquear** esas horas, su perfil activo también necesita el permiso correspondiente (consulta **Quién aprueba las horas del equipo** en la guía de [Perfiles](/profiles)); entre los perfiles que vienen listos, Sócio revisor, Gerente jurídico y Coordenador los tienen, y Advogado no. La pantalla del grupo avisa cuando un responsable no tiene un perfil que le permita aprobar, y el informe de migración lista a esos responsables.

Por ahora, los grupos valen en la Hoja de tiempo; marcar las otras áreas registra para qué sirve el grupo.

## Modificar, inactivar y quitar

Abre el grupo desde la lista y cambia lo que necesites; un solo **Guardar** graba todo. Para sacar a alguien del grupo, usa el botón de quitar en su fila: al guardar, la pantalla pide confirmación. Un profesional inactivado después de entrar al grupo sigue en la lista, en gris. La columna **Desde** muestra el día en que cada uno entró al grupo. Sacar a alguien del grupo termina su participación ese día (ese mismo día ya no cuenta), y cambiar su función termina la participación anterior y empieza una nueva el mismo día; quien sale y vuelve empieza de nuevo. Nada se pierde: queda en el historial.

Los grupos no se eliminan: desmarca **Activo** para **inactivarlo**. Un grupo inactivo no da ningún derecho a sus responsables, al instante; la pantalla pide confirmación antes. Para volver a usarlo, marca Activo otra vez.

## Responsable e integrante a la vez

Un profesional puede ser **responsable e integrante del mismo grupo**: agrégalo dos veces, una en cada función. Lidera a los integrantes del grupo, como cualquier responsable, y, como integrante, lo lideran los **demás** responsables, que ven, registran y aprueban sus horas con los derechos sobre los integrantes, aunque no esté marcado **Los responsables se ven entre sí**. Es el caso, por ejemplo, de un abogado sénior que coordina a los juniors y cuyas horas aprueba el socio del mismo grupo. Como en LegalDesk 12, esto no vale en los grupos de **Equipo jurídico (indicadores)**: en ellos cada profesional entra una sola vez y no puede estar en otro equipo jurídico.

**Aprobación entre responsables:** un responsable aprueba las horas de otro responsable del grupo cuando el grupo marca **Los responsables se ven entre sí** y da **Modificar** en **Derechos entre responsables**. Nadie aprueba sus propias horas. Cuando las funciones y los derechos del grupo permiten que dos profesionales aprueben las horas del otro (por ejemplo, dos que son responsables e integrantes), la pantalla del grupo lo avisa, y el **Informe de migración** señala los grupos traídos de LegalDesk 12 en esa situación: LegalDesk 12 lo permitía y se mantuvo.

## Fechas de entrada y salida

Cada participación tiene un **primer día** (columna **Desde**) y, cuando termina, un día de **salida**. Esas fechas deciden **quién ve, registra y aprueba las horas de qué días**: un responsable solo actúa sobre las horas de un integrante de los días en que **ambos** estaban en el grupo. Las horas de un día anterior a la entrada del responsable, o posterior a su salida (o a la del integrante), no son suyas.

- **Al agregar** a alguien, el primer día es hoy. Puedes elegir un día **en el pasado**: por ejemplo, para que un nuevo responsable apruebe los meses que siguen abiertos, pon como primer día el inicio de esos meses. No puede ser después de hoy. Recuerda que el responsable obtiene esos días: ve y modifica las horas, aprueba y deshace aprobaciones de otros responsables y termina desbloqueos antiguos; por eso, para un primer día de hace más de tres meses, la pantalla pide confirmación.
- **Para corregir** cuándo entró alguien, cambia el **Desde** de una participación actual y guarda.
- **Para terminar** una participación en un día ya pasado, completa **Salida el** y guarda: desde ese día el grupo deja de valer para el profesional (ese mismo día ya no cuenta). No puede ser después de hoy; para quien sale hoy, basta con quitarlo.
- **Al cambiar la función**, la nueva función empieza hoy (o el día que elijas en **Desde**) y la anterior termina ese mismo día.
- Un profesional tiene **una participación a la vez por función** en cada grupo: las fechas no pueden superponerse con otra participación suya en la misma función, actual o terminada. Una participación como responsable y otra como integrante pueden existir al mismo tiempo (ver arriba).

Las participaciones terminadas aparecen en **Participaciones terminadas**, con el período de cada una, y todo cambio de fecha queda en el historial, por ejemplo `members: +BF (Leader) from 2026-10-01` o `members: BF (Member) from 2026-11-02 → 2026-10-01`.

## Historial

Cada grupo guarda su **Historial**: quién lo modificó, cuándo y qué, un cambio por línea y en el idioma de la pantalla, por ejemplo "Integrantes: +BF (Integrante), −CF" (entró BF como integrante, salió CF) o "Grupo desactivado". Los profesionales aparecen por su sigla. El historial no se puede modificar; las filas grabadas antes de este formato, y las de la migración, aparecen como se registraron.

## En la página del profesional

La página de cada profesional muestra la sección **Grupos de trabajo**: los grupos de los que forma parte, su función en cada uno y para qué se usan. Haz clic en el nombre para abrir el grupo.

## Buscar, filtrar y exportar

Busca por nombre y usa las pestañas **Activos**, **Inactivos** y **Todos**. En **Más filtros**, filtra por uso; en **Filtro avanzado**, combina condiciones como "Gastos es sí" o "Integrantes mayor que 10". Haz clic en el título de una columna para ordenar. **Exportar** descarga la lista tal como está en pantalla, en CSV.

## Migración desde LegalDesk 12

Los grupos de trabajo y sus integrantes vienen de LegalDesk 12 tal como están: la "R" pasa a Responsable y la "I", a Integrante. Los indicadores "Oportunidades" y "Asuntos jurídicos" de LegalDesk 12 no los usaba ninguna pantalla y no se traen como usos. Los grupos cuyos responsables tenían derechos sobre los integrantes sin que el grupo se usara para horas o gastos aparecen en el **Informe de migración**: en LegalDesk esos derechos valen solo en los usos del grupo, así que revisa si el grupo necesita el Registro de horas. Un integrante cuyo profesional no vino en la migración, o con función desconocida, pasa a ser un **pendiente de registro** del grupo; se resuelve cuando revisas los integrantes y guardas el grupo. Hasta el cambio definitivo, LegalDesk 12 sigue valiendo: **cada nueva carga reemplaza lo que se cambió aquí** en los grupos que vinieron de allí (nombre, usos, derechos, integrantes y Activo), y un grupo eliminado allí se inactiva aquí. Haz los cambios en LegalDesk 12 hasta el cambio definitivo, o repítelos aquí después. Como en LegalDesk 12, un integrante que vino de allí cubre todas las horas traídas, de cualquier fecha. El **Informe de migración** también señala los grupos solo de gastos cuyos responsables tenían derechos sobre los integrantes (en LegalDesk 12 eso valía también para las horas; aquí no, salvo que el grupo se use para el Registro de horas) y los grupos donde un profesional aparecía más de una vez (queda una sola vez, como Responsable si alguna de las filas lo era).

# Profesionales

Registra a las personas del estudio cuyas horas se registran: socios, abogados, pasantes y paralegales. Cada profesional es una **persona física** ya registrada (o registrada aquí) y tiene una sigla, una categoría y un estado (Activo o Inactivo). Solo los **administradores del estudio** modifican profesionales y categorías; todos los usuarios pueden consultarlos.

## Antes de empezar: categorías

En [Administración › Categorías](/professionals/categories), registra las categorías del estudio (por ejemplo, Socio, Asociado sénior, Pasante), con una sigla y un nombre. El tarifario asignará un valor por hora a cada categoría. Una categoría **inactiva** ya no puede elegirse, pero los profesionales que la tienen la mantienen en su historial. No hay eliminación.

El **límite de horas por día** es opcional: lo máximo que un profesional de la categoría registra en un mismo día (por ejemplo, 6:00 para pasantes; vacío, solo vale el límite de 24 horas). Se verifica con la categoría del **mes del registro**: si un pasante fue promovido, los meses anteriores a la promoción mantienen el límite de pasante y los siguientes, el de la nueva categoría.

## Registrar un profesional

1. En **Profesionales**, haz clic en **Nuevo profesional** (o usa **Nuevo › Profesional**).
2. En **Persona**, busca a la persona por nombre o CPF (documento brasileño de persona física) y haz clic en **Elegir**. Si todavía no existe, haz clic en **Registrar nueva persona** e ingresa nombre, CPF y correo electrónico. Una persona que ya es profesional no puede elegirse de nuevo.
3. Ingresa la **sigla** (hasta 10 caracteres, única), la **categoría**, si es **socio** o **revisor** y las **horas diarias esperadas**.
4. Ingresa la **fecha de ingreso** y, si la persona entra en LegalDesk, su **usuario de acceso**. Sin usuario, no podrá registrar horas.
5. Haz clic en **Guardar**.

Los datos de la persona (nombre, CPF, correo) valen para todos sus roles: si también es cliente o pagadora, el cambio aparece allí. Usa **Editar datos de la persona** en la pantalla del profesional.

## Cambios de categoría: vigencia mensual

La categoría, el socio y las horas diarias tienen **vigencia mensual**: las horas de cada mes se clasifican con los valores de ese mes. Al cambiar uno de ellos, elige **Vigente desde** (el mes actual, un mes pasado para corregir o un mes futuro para programar un ascenso). El cambio vale desde ese mes en adelante y reemplaza los cambios posteriores del historial; la pantalla avisa antes de guardar. El **Historial mensual** muestra cada período, el vigente y los programados.

## Oficina y grupo de práctica

Cada profesional debe tener una **oficina** (donde trabaja) y un **grupo de práctica** (su equipo), elegidos en **Administración › Listas de referencia**; sin ellos el registro no se guarda. Los feriados de la oficina cuentan en el cierre de horas y en la meta de horas del profesional. Como la categoría, ambos valen por mes: un cambio vale desde el mes en **Vigente desde**, y los meses anteriores conservan la oficina y el grupo que tenían. Solo se pueden elegir elementos activos; el profesional conserva un elemento que luego se desactiva. La lista filtra por oficina y grupo de práctica y ordena por sus nombres, y la exportación incluye ambos.

En la migración desde LegalDesk 12, la oficina y el grupo de cada mes vienen del historial mensual del profesional; uno que no se migró, o que estaba vacío allí (en el registro o en algún mes del historial), deja el campo vacío con un **pendiente de registro** que lista los meses; en esos meses, los días del profesional cuentan solo los feriados de todo el estudio y los nacionales.

**Corregir período.** En el historial de períodos, **Corregir período** cambia solo la oficina y el grupo de práctica de ese período, por ejemplo un mes migrado sin ellos o con la oficina equivocada: la categoría, las horas, el indicador de socio y los períodos siguientes no cambian. Ingresa el motivo; la corrección queda en el historial del profesional. Se puede elegir una oficina o un grupo ya desactivado, porque el período es pasado. El pendiente solo se resuelve cuando ningún período queda sin oficina (o sin grupo de práctica); guardar otros campos no lo resuelve.

## Inactivar o reactivar

Abre el profesional y haz clic en **Inactivar**: indica el motivo y la fecha de egreso (hoy o antes). Para deshacerlo, haz clic en **Reactivar** e indica el motivo. Todo queda en el historial de estado, con quién y cuándo. Los profesionales nunca se eliminan.

## Encontrar un profesional

Busca por nombre, sigla, matrícula, usuario o CPF. Usa las pestañas **Activo**, **Inactivo** y **Todos**, y **Más filtros** para categoría, socio, usuario, oficina, grupo jurídico y pendientes de registro.

## Campos del estudio

El administrador puede agregar campos y organizar la pantalla en **Configuración**, como en los clientes.

## Ordenar, filtrar y exportar

- **Ordenar:** haz clic en el título de una columna para ordenar de forma ascendente; vuelve a hacer clic para descendente y una vez más para volver al orden predeterminado. Con **Shift+clic**, la columna se suma como siguiente criterio (hasta tres) y un número junto a la flecha muestra el orden. Con el teclado: Tab hasta el título y Enter (Shift+Enter para sumar).
- **Filtro avanzado:** haz clic en **Filtro avanzado** y elige el campo, el operador (por ejemplo _contiene_, _es desde el_, _está entre_, _es_) y el valor. Con **Agregar condición** combinas varias: la lista muestra solo los registros que cumplen todas. En un campo con opciones, marca más de una para aceptar cualquiera. Luego haz clic en **Aplicar filtro**.
- Cada condición aparece como una etiqueta sobre la lista: haz clic en la × para quitarla, o en **Borrar filtros** para quitarlas todas.
- El orden y los filtros quedan en la dirección de la página. Guárdala en favoritos o envíala a un colega para abrir la misma lista.
- **Exportar** genera un archivo CSV de la lista, con los filtros y el orden actuales, que se abre en Excel. Hasta 10.000 filas el archivo se descarga al instante; si hay más, LegalDesk pregunta si quieres exportar en segundo plano, prepara el archivo mientras sigues trabajando y te avisa en la campana cuando está listo. Los archivos están en [Mis exportaciones](/exports). El máximo es 1.000.000 de filas, lo que una planilla puede abrir.

Por ejemplo, los socios de una categoría: _Socio es igual a Sí_ y _Categoría es …_. La lista de categorías también ordena y filtra así.

## Ayuda en pantalla

Cada página de profesionales (lista, registro y categorías) muestra un recorrido guiado en tu primera visita. Para volver a verlo, o para leer la ayuda de cada campo, haz clic en **Ayuda** (?) arriba en la pantalla.

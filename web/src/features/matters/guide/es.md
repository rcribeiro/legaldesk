# Asuntos

El asunto es la unidad de trabajo y de facturación de un cliente: en él se registran horas, gastos y facturas. Cada asunto tiene un número y un **código** (por ejemplo, 1023/7, el código del cliente y el número; el formato y si la numeración es por cliente o única para el estudio se definen en Administración › Configuración › Numeración), un título único para el cliente y un estado (En curso o Cerrado).

## Abrir un asunto

Solo los perfiles con el permiso **Registrar y modificar asuntos** abren y modifican asuntos; entre los perfiles del sistema, Faturista, Administrador de faturamento y Administrador. Los demás consultan los asuntos.

1. En **Asuntos**, haz clic en **Nuevo asunto** (o en **Nuevo asunto** en la pantalla del cliente).
2. Elige el **cliente** e ingresa el **título**. Si quieres, indica el **asunto principal**.
3. Haz clic en **Guardar**. El número es el siguiente de la secuencia; si el estudio permite escribir el código, indícalo en **Número del asunto** (debe estar libre) o déjalo en blanco.

Los clientes cerrados, o que no aceptan nuevos asuntos, no pueden recibir asuntos nuevos.

## Responsables y clasificación

En **Responsables y clasificación**:

- **Socio responsable:** un socio activo, o un profesional activo marcado como **revisor**. Un asunto nuevo empieza con el socio responsable del cliente; puedes cambiarlo.
- **Solicitante** (quien pidió abrir el asunto) y **originador** (quien trajo el trabajo): cualquier profesional activo.
- **Revisor del asunto:** revisa las horas del asunto antes de facturar; un socio, o un profesional marcado como revisor.
- **Otros revisores:** otros profesionales que también revisan las horas del asunto, además del socio responsable y el revisor del asunto (por ejemplo, un abogado sénior que acompaña al cliente). Cualquier profesional activo, hasta 20 por asunto; elige uno a la vez y usa la × para quitarlo. **El orden cuenta**: en la prefactura, el asunto va primero al revisor del asunto, luego al socio responsable y luego a los otros revisores, en este orden. Cada uno muestra su número; usa las flechas ↑ y ↓ para cambiar el orden y guarda el asunto. Quien agregas entra al final de la lista. El socio responsable y el revisor del asunto no van aquí: ya revisan el asunto.
- **Oficina**, **área de práctica** y **subárea:** vienen de **Administración › Listas de referencia**. Elige primero el área: la subárea pertenece a ella.

El asunto conserva estos valores cuando un profesional luego se va o deja de ser socio, o cuando un elemento se desactiva; para elegirlos de nuevo, deben estar activos. Todos los campos son opcionales; el estudio puede volverlos obligatorios en el diseño de la pantalla.

En la lista, el **Filtro avanzado** ofrece cada uno; la lista ordena por los nombres de la oficina, el área y la subárea, pero no por el nombre de un profesional. La exportación incluye todos, con siglas y nombres. El campo **Revisor (cualquier rol)** muestra los asuntos en los que un profesional es socio responsable, revisor del asunto o uno de los otros revisores; la exportación trae la columna **Otros revisores**, con los nombres en el orden del asunto, separados por punto y coma.

En la migración desde LegalDesk 12, estos campos vienen de la oficina, el área y la subárea del asunto y de sus profesionales responsable, solicitante, originador y revisor. Un valor que la migración no encuentra deja el campo vacío y aparece como **pendiente de registro** con el valor anterior: elige el correcto y guarda. Los **otros revisores** vienen de los revisores del asunto en LegalDesk 12, en su orden de revisión de allí (los que no tienen orden van al final); uno que no se migró queda fuera y aparece como pendiente, y un asunto con más de 20 recibe los 20 primeros, también con un pendiente.

## Facturación y pagadores

Al guardar un asunto nuevo, recibe su propio **acuerdo de facturación**: factura los honorarios, servicios tarifados, gastos y honorarios de éxito del asunto desde el mes de apertura, con el cliente pagando el 100 % en su dirección principal. Los **pagadores** y sus porcentajes están en el acuerdo, no en el asunto: consulta la guía de Acuerdos de facturación.

El recuadro **Facturación**, en la pantalla del asunto (solo para quien tiene **Ver acuerdos de facturación** o modifica acuerdos), muestra qué acuerdo factura cada tipo de registro este mes. Un tipo sin acuerdo aparece como **Sin cobertura** y no se facturará. Usa **Cambiar acuerdo…** para pasar un tipo de registro a otro acuerdo del mismo cliente desde un mes, por ejemplo para facturar juntos los gastos de varios asuntos.

En la lista de asuntos, la columna **Acuerdo de facturación** muestra qué acuerdo factura cada asunto este mes, con un enlace a él. Cuando los tipos de registro los facturan acuerdos distintos (por ejemplo, los gastos un acuerdo que reúne varios asuntos), aparecen todos, cada uno con los tipos que factura. **Sin acuerdo de facturación** significa que nada del asunto está cubierto este mes. En el **Filtro avanzado**, el campo **Acuerdo de facturación** busca un acuerdo por nombre o código y muestra los asuntos que factura este mes; la exportación trae los mismos acuerdos. La columna, el filtro y las columnas de la exportación solo aparecen para quien tiene el permiso **Ver acuerdos de facturación** (en los perfiles estándar: Administrador, Sócio revisor, Faturista, Administrador de faturamento y Administrador financeiro).

## Asuntos hijos

Un asunto con **asunto principal** es un asunto hijo, y siempre se factura con los **acuerdos de facturación del asunto principal**: nunca tiene un acuerdo propio.

- Al abrir un asunto hijo, cada tipo de registro entra en los acuerdos que facturan el mismo tipo en el asunto principal desde el mes de apertura (con una fecha de apertura pasada, sigue cada cambio de acuerdo que tuvo el principal desde entonces). Si el asunto principal no tiene acuerdo desde ese mes, el hijo recibe uno propio, como cualquier asunto.
- Cuando cambia el acuerdo de un tipo de registro del asunto principal, sus asuntos hijos (y los hijos de ellos) cambian con él, desde el mes actual; los meses que ya están en una prefactura se quedan donde están.
- La tarjeta **Facturación** de un asunto hijo dice "Facturado por el acuerdo de facturación del asunto principal", y **Cambiar acuerdo…** queda deshabilitado: para cambiarlo, cambia el acuerdo del asunto principal.
- Al indicar un asunto principal en un asunto que ya existe, si sus registros se facturan con otro acuerdo, LegalDesk pregunta si quieres **mover la cobertura al acuerdo del asunto principal**. Si confirmas, cada tipo de registro pasa al acuerdo del asunto principal desde este mes y se guarda el asunto. Los registros de meses anteriores siguen con el acuerdo que los facturaba.

En la lista de asuntos, la columna **Asunto principal** muestra el código del asunto principal, con un enlace a él. En el **Filtro avanzado**, el campo **Asunto principal** muestra los hijos de un asunto o, con _está vacío_, los asuntos que no son hijos de ninguno. La exportación incluye el código y el título del asunto principal.

## Cerrar, bloquear y desactivar

- **Cerrar/Reabrir** requiere un motivo, que queda en el historial.
- **Bloquear horas** o **Bloquear gastos** impide nuevos registros sin cerrar el asunto; también requiere un motivo.
- **Desactivar** solo oculta el asunto de las listas de selección.

## Ordenar, filtrar y exportar

- **Buscar:** la caja de búsqueda entiende el código del asunto (63/2, con barra, guion o punto), el código del cliente seguido de barra (63/, todos sus asuntos), el CNPJ del cliente, o el CPF si tu perfil puede ver CPF (con o sin puntuación) y palabras del título o del nombre del cliente, en cualquier orden y sin acentos: lo mismo que la elección de asunto en la Hoja de tiempo. Cada palabra vale por el comienzo de las palabras ("labo" encuentra "laboral", "boral" no), y las letras sueltas se ignoran. Una palabra muy común, como un apellido (Silva), también funciona: si todas las palabras son así, la lista muestra los asuntos encontrados entre los primeros resultados, los totales aparecen con "+" y un aviso pide otra palabra o un filtro para ver el resto; la exportación los incluye todos y se genera en segundo plano. Una palabra que encuentra un cliente con miles de asuntos también cuenta como amplia: para ver todos los asuntos de un cliente, usa su código con barra (63/) o el filtro de cliente.
- **Ordenar:** haz clic en el título de una columna para ordenar de forma ascendente; vuelve a hacer clic para descendente y una vez más para volver al orden predeterminado. Con **Shift+clic**, la columna se suma como siguiente criterio (hasta tres) y un número junto a la flecha muestra el orden. Con el teclado: Tab hasta el título y Enter (Shift+Enter para sumar).
- **Filtro avanzado:** haz clic en **Filtro avanzado** y elige el campo, el operador (por ejemplo _contiene_, _es desde el_, _está entre_, _es_) y el valor. Con **Agregar condición** combinas varias: la lista muestra solo los registros que cumplen todas. En un campo con opciones, marca más de una para aceptar cualquiera. Luego haz clic en **Aplicar filtro**.
- Cada condición aparece como una etiqueta sobre la lista: haz clic en la × para quitarla, o en **Borrar filtros** para quitarlas todas.
- El orden y los filtros quedan en la dirección de la página. Guárdala en favoritos o envíala a un colega para abrir la misma lista.
- Recorre la lista con **Anterior** y **Siguiente**, en el pie; la posición (por ejemplo "11–20 de 70") muestra dónde estás, y **Por página** define cuántas filas tiene cada página. No hay salto a un número de página: para llegar a un registro, busca, filtra u ordena por la columna que conoces.
- **Exportar** genera un archivo CSV de la lista, con los filtros y el orden actuales, que se abre en Excel. Hasta 10.000 filas el archivo se descarga al instante; si hay más, LegalDesk pregunta si quieres exportar en segundo plano, prepara el archivo mientras sigues trabajando y te avisa en la campana cuando está listo. Los archivos están en [Mis exportaciones](/exports). El máximo es 1.000.000 de filas, lo que una planilla puede abrir.

Por ejemplo, los asuntos con registro de horas bloqueado abiertos desde 2024: _Registro de horas bloqueado es igual a Sí_ y _Fecha de apertura es desde el 01/01/2024_.

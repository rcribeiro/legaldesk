# Tarifarios

Un **tarifario** da la **tarifa horaria de cada categoría** de profesional, en una moneda, a partir de un mes. Cada asunto factura sus horas con el tarifario indicado en sus **tarifas**. Los tarifarios están en [Facturación › Tarifarios](/rates/tables).

## Quién los ve y quién los cambia

Las tarifas horarias son información reservada del estudio. Solo ve los tarifarios, las tarifas de los asuntos y el tarifario predeterminado de los clientes quien tiene el permiso **Consultar tarifarios y excepciones de tarifa**; solo los cambia quien tiene **Editar tarifarios y excepciones de tarifa**. En los perfiles que trae el sistema, los consultan el Sócio revisor, el Faturista y el Administrador de faturamento, y los cambian el Faturista y el Administrador de faturamento. Abogados, pasantes, paralegales y secretarias no ven tarifas.

## Crear un tarifario

Ingresa la **sigla** (hasta 10 caracteres, única en el estudio), el **nombre**, la **moneda** (elegida entre las monedas activas del estudio por código ISO o nombre, como USD o dólar; quien administra Tipos de cambio e índices activa otras) y el mes desde el que valen las tarifas. **La moneda no cambia después**: todas las tarifas del tarifario y las excepciones sobre él están en esa moneda. Para facturar en otra moneda, crea otro tarifario. En un tarifario traído de SISJURI, la moneda llega por las monedas migradas (la "R" pasa a BRL); una moneda antigua sin código ISO nunca se cambia por otra: la carga guarda la moneda predeterminada del estudio solo para no perder el tarifario, con un pendiente de registro, y los asuntos que usan el tarifario no se facturan. En el tarifario, elige la moneda correcta (o mantén la mostrada) y haz clic en **Confirmar moneda**: es la única vez que cambia la moneda de un tarifario. Informar el código ISO de esa moneda en Tipos de cambio e índices y volver a ejecutar la carga también lo resuelve.

Un tarifario **inactivo** no se puede elegir para asuntos nuevos ni como predeterminado de un cliente; los asuntos que ya lo usan lo mantienen.

## Vigencias: las tarifas mes a mes

Las tarifas de un tarifario cambian por **vigencia**: cada vigencia vale desde su mes hasta el mes anterior a la siguiente. Por ejemplo, con una vigencia de 01/2026 (Abogado 400,00) y otra de 01/2027 (Abogado 450,00), las horas de noviembre de 2026 valen 400,00 y las de marzo de 2027, 450,00.

- Una **nueva vigencia** empieza con las tarifas de la anterior; cambia solo lo que cambia.
- Una categoría **en blanco** no tiene tarifa en esa vigencia: las horas de profesionales de esa categoría quedan con **valor cero**.
- Las tarifas aceptan hasta 4 decimales y nunca se redondean.
- **Eliminar una vigencia** hace que la anterior valga también en esos meses. El tarifario siempre tiene al menos una.
- Cambiar una vigencia pasada está permitido: **las horas ya facturadas nunca cambian de valor**.

La categoría de cada profesional en un mes viene de su registro (el período de ese mes), no del tarifario.

## Tarifas del asunto

En el panel **Tarifas** del asunto están, mes a mes, el **tarifario** del asunto y, si existe, una **tarifa horaria del asunto**:

- **Según el tarifario**: la tarifa de la categoría en el tarifario.
- **Tarifa horaria única**: todas las horas del asunto valen esta tarifa en lugar de la del tarifario.
- **Tarifa horaria máxima**: la tarifa del tarifario, limitada a este valor. Por ejemplo, con un máximo de 380,00, un abogado de 400,00 sale a 380,00 y un pasante de 150,00 sigue en 150,00.

La tarifa horaria máxima limita la **tarifa**; no es el tope de un acuerdo de facturación, que limita el total facturado.

Cada fila vale desde su mes hasta la siguiente, y dos filas no pueden empezar en el mismo mes. Un asunto con **asunto principal** puede **heredar sus excepciones de tarifa**; los asuntos migrados no heredan, como en el sistema anterior. Un asunto sin tarifario tiene sus horas sin valor hasta que se indique uno.

## Tarifario predeterminado del cliente

En el registro del cliente, el **tarifario predeterminado** se **copia** a los asuntos nuevos del cliente, desde su mes de apertura. Cambiarlo después no altera los asuntos existentes: cambia las tarifas de cada asunto.

## Excepciones de tarifa

Una **excepción de tarifa** cambia la tarifa horaria de una **categoría** o de un **profesional**, desde un mes y, si quieres, hasta un mes. Están en [Facturación › Excepciones de tarifa](/rates/rules), en el panel **Tarifas** del asunto o en el del cliente. Vale:

- **en un tarifario**: la tarifa propia de un profesional en ese tarifario (por ejemplo, un socio que cobra 650,00 en un tarifario donde su categoría vale 600,00). En un tarifario la excepción es siempre de profesional: la tarifa de la categoría es el propio tarifario;
- **en un cliente**: en todos los asuntos del cliente. Una reducción del 10% para todo el cliente es **una** excepción, no una por asunto;
- **en un asunto**: en ese asunto y en los asuntos vinculados que heredan sus excepciones.

**Ajustes:** **sumar porcentaje** (−10% reduce un 10%), **sumar monto** (puede ser negativo), **tarifa horaria fija** y, solo para profesional, **usar la tarifa de la categoría** (ignora la tarifa propia del profesional en el tarifario). Prefiere porcentaje o monto: una tarifa fija no sigue el reajuste anual del tarifario.

**Sumar o reemplazar.** Un porcentaje o monto puede **sumar a las excepciones anteriores** (se aplica sobre la tarifa ya ajustada) o **reemplazarlas** (se aplica sobre la tarifa del tarifario o la tarifa horaria única, ignorando las excepciones anteriores de su tipo). Por ejemplo, con el tarifario en 400,00, una excepción del cliente de −10% y una del asunto de +50,00: sumando, 410,00; reemplazando, 450,00. En el sistema anterior era el campo "Cumulativa?".

**Categoría en la factura.** En una excepción de profesional puedes elegir la categoría impresa en la prefactura y en la factura. No cambia la tarifa.

**Sin superposición.** Dos excepciones del mismo lugar y de la misma categoría o profesional no valen en el mismo mes; finaliza la anterior antes de crear la nueva. Una excepción en una moneda distinta del tarifario del asunto no vale en ese asunto.

**Finalizar y eliminar.** Una excepción que ya empezó se **finaliza** en el último mes en que vale; queda en el historial. Solo se pueden eliminar excepciones que todavía no empezaron.

Recorre la lista con **Anterior** y **Siguiente**, en el pie; la posición (por ejemplo "11–20 de 70") muestra dónde estás, y **Por página** define cuántas filas tiene cada página. No hay salto a un número de página: para llegar a una excepción, filtra u ordena por la columna que conoces.

## Cómo se calcula la tarifa horaria

Para las horas de un profesional en un asunto y un mes, la tarifa horaria sale de estos pasos, en este orden:

1. la tarifa de la **categoría** del profesional ese mes en el tarifario del asunto, o su **tarifa propia** en ese tarifario, si existe;
2. la **tarifa horaria única** del asunto, si existe, la reemplaza (un asunto vinculado sin tarifa propia usa la del asunto principal);
3. las excepciones de **categoría**: primero la del cliente, después la del asunto principal (cuando el asunto hereda) y por último la del asunto;
4. las excepciones del **profesional**, en el mismo orden;
5. la **tarifa horaria máxima** del asunto limita el resultado, que nunca queda negativo.

El **valor del registro** es la tarifa horaria por el **tiempo facturable** (en minutos ÷ 60), redondeado como el estudio eligió en Configuración › Valor de las horas. Los registros no facturables valen cero. La tarifa horaria nunca se redondea.

**Explicar tarifa.** En el panel Tarifas del asunto, **Explicar tarifa** muestra, para un profesional y un mes, cada paso anterior con el tarifario, la excepción o la tarifa del asunto que lo produjo, el valor antes y después, y la categoría impresa en la factura. Quien puede ver importes de facturación tiene este botón.

## Historial

Todo cambio de un tarifario, de una vigencia, de las tarifas de un asunto o del tarifario predeterminado de un cliente queda registrado, con quién, cuándo y los valores antes y después.

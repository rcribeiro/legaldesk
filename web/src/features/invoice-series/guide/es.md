# Series de facturas

En **Administración › Series de facturas**, el administrador de facturación define de dónde sale el número de cada factura y de cada borrador. Cada **oficina de facturación** tiene su numeración, continua y **sin saltos**: las facturas reciben números seguidos, en el orden en que se emiten, y ningún número se usa dos veces. Una factura anulada conserva su número para siempre.

## Por qué el número no puede retroceder

El número de la factura es el control del propio estudio: el cliente, los sistemas de e-billing, finanzas y la auditoría lo usan para encontrar cada documento, y un salto parece un documento perdido. Por eso el **próximo número solo sube**. Si necesitas saltar números, sube el próximo número o reserva un rango; nunca se puede bajar por debajo del último número ya emitido.

En Brasil, el estudio jurídico emite **factura** (_fatura_), nunca _duplicata_: el Código de Ética y Disciplina de la OAB no permite librar _duplicata_ por honorarios, y la factura no puede protestarse (Resolución 02/2015, art. 52; Ley 5.474/1968, art. 20). El número de la factura tampoco es el de la **nota fiscal de servicio (NFS-e)**, que tiene numeración propia, controlada por el municipio.

## Crear una serie

1. Haz clic en **Nueva serie**.
2. Elige la **oficina de facturación** y si la serie numera **facturas** o **borradores**.
3. Para facturas, elige el **tipo de serie**:
   - **Estándar:** numera todas las facturas de la oficina. Toda oficina que factura la necesita.
   - **Moneda extranjera**, **solo gastos** y **con honorarios** son opcionales: cuando la oficina tiene una, las facturas de ese tipo usan esa serie, y las demás siguen en la estándar. **Con honorarios** numera toda factura que cobra honorarios, también las que cobran gastos junto, como el sistema anterior; **solo gastos**, las que cobran solo gastos. La moneda extranjera va primero: una factura en dólares usa la serie de moneda extranjera si la oficina la tiene. Por ejemplo, con una serie de moneda extranjera, una factura en dólares recibe el número de esa serie; una en reales, el de la estándar.
4. Ingresa el **primer número**. Opcionalmente, el **último número permitido** (la serie no emite por encima de él, y la emisión se rechaza hasta que alguien suba el límite) y un **prefijo** de hasta 10 caracteres, como _SP-_, que sale en la factura y en el archivo LEDES antes del número.
5. Haz clic en **Guardar**: la pantalla lo confirma y muestra la serie en la lista.

Una oficina nunca repite un número de factura, en ninguna de sus series. Por eso las series de facturas de una oficina no pueden tener números en común: antes de crear una serie opcional, indica en la estándar un **último número permitido** menor que el primer número de la nueva. Una serie nueva, o un último número cambiado, que tendría números de otra serie de la oficina se rechaza, y la pantalla dice con qué rango.

Los borradores tienen una sola serie por oficina, separada de las facturas.

### Desde una prefactura

Cuando una prefactura no se puede emitir porque la oficina no tiene serie activa, su aviso ofrece **Crear la serie de esta oficina**. El enlace abre esta página mostrando solo las series de esa oficina, con una etiqueta **Oficina: …**, y dice si todavía falta la serie. Si falta, el formulario de nueva serie viene con la oficina y el documento completados: indica el primer número (continuando la numeración del sistema anterior, si corresponde) y guarda. La × de la etiqueta vuelve a mostrar todas las oficinas.

## Continuar la numeración del sistema anterior

En la migración, cada serie empieza justo después del último número que usó el sistema anterior en esa oficina, con los mismos rangos reservados y las mismas numeraciones separadas (moneda extranjera, gastos, honorarios). Esas series muestran el ícono de **traída del sistema anterior**. Hasta el cambio de sistema, cada nueva carga solo hace avanzar el próximo número, nunca retroceder, y mantiene el último número permitido que cambiaste.

Si un rango traído del sistema anterior tiene números en común con una serie creada aquí, las dos aparecen con la marca **Rango superpuesto**. Antes de emitir facturas, indica, en la serie que empieza antes, un **último número permitido** menor que el primer número de la otra.

## Rangos reservados

Un **rango reservado** es un intervalo de números que la serie salta, por ejemplo números que el estudio usa en facturas hechas a mano. Si el próximo número cae en un rango, la factura recibe el primer número después de él. En **Acciones › Rangos reservados**, ingresa el número inicial y final y, si quieres, el motivo. Dos rangos de la misma serie no pueden superponerse. Un rango que la serie todavía no alcanzó se puede quitar; después de que la serie lo pasó, queda, para que el historial explique los números saltados.

## Editar, desactivar e historial

En **Acciones › Editar**, cambia el próximo número (solo hacia arriba), el último número permitido y el prefijo. **Desactivar** pide confirmación. Desactivar una serie de **Moneda extranjera**, **Solo gastos** o **Con honorarios** hace que esas facturas usen la serie **Estándar** de la oficina hasta que la reactives. Solo sin una serie **Estándar** (o de borradores) activa la oficina deja de emitir esos documentos, hasta que la reactives o crees otra. **Historial** muestra cada cambio: quién, cuándo y qué cambió.

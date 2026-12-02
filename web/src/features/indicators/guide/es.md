# Tipos de cambio e índices

En **Administración › Tipos de cambio e índices** están los **tipos de cambio** (cuánto vale una moneda en otra en un día), los **índices de reajuste** (IPCA, IGP-M y los del estudio, mes a mes) y las **monedas** del estudio. Todos los usuarios pueden consultarlos; quienes tienen permiso para editar tipos de cambio e índices (por defecto, **Faturista**, **Administrador de faturamento** y **Administrador financeiro**) los ingresan e importan.

## Tipos de cambio

Un tipo de cambio dice cuánto vale **1 unidad de la moneda de origen** en la **moneda de destino** en un día: por ejemplo, USD → BRL 5,1234 el 09/03/2027 significa que 1 dólar valía R$ 5,1234.

LegalDesk importa del Banco Central de Brasil la **PTAX de cierre** (tipo vendedor) de las monedas **activas** que tienen **código ISO**, contra el real, varias veces al día. La PTAX solo existe en días hábiles. **Importar ahora** trae en el momento los tipos de cambio y los índices que faltan. Si el Banco Central no responde, la página indica qué fuentes fallaron; inténtalo más tarde o ingresa el tipo de cambio.

Para ingresar un tipo de cambio, haz clic en **Ingresar tipo de cambio**, elige las monedas, la fecha y el valor (hasta 10 decimales). Si el estudio ya ingresó uno para el mismo par y día, se reemplaza. Solo se pueden eliminar los que ingresó el estudio; los importados y los traídos del sistema anterior quedan como registro.

**Qué tipo de cambio vale para una fecha.** La regla es la de los sistemas anteriores: vale el del **día anterior** a la fecha. Si ese día no tiene tipo de cambio (un fin de semana o feriado), vale el más reciente de los **5 días hábiles** anteriores. Vale el par directo (USD → BRL) cuando existe; si solo existe el inverso (BRL → USD), se usa 1 dividido por él, sin redondear. Cuando el mismo día tiene la PTAX y un tipo de cambio ingresado por el estudio, vale el del estudio. Sin ningún tipo de cambio en esos días, LegalDesk no inventa un valor: lo que lo necesitaba no se calcula y aparece un pendiente. SISJURI exigía el tipo de cambio del día exacto (facturar un lunes obligaba a cargar el del domingo); LegalDesk busca en los días hábiles anteriores porque la PTAX no se publica los fines de semana ni los feriados. Los 5 días hábiles y la preferencia por el tipo de cambio del estudio son valores por defecto: el administrador del estudio puede cambiarlos en [Configuración](/settings), en la sección Tipos de cambio (con 0 días, solo vale el día exacto, como en SISJURI).

## Índices de reajuste

Elige el índice y el año para ver el valor de cada mes. El IPCA, el INPC (IBGE), el IGP-M y el IGP-DI (FGV) se importan del Banco Central (SGS) en los últimos 24 meses; cuando el Banco Central revisa un mes ya importado, el valor se actualiza y el cambio queda en el historial. Un valor ingresado por el estudio nunca se sobrescribe con la importación.

Para ingresar o corregir el valor de un mes, escríbelo en la fila del mes y haz clic en **Guardar**. Solo se pueden eliminar los valores ingresados por el estudio; los importados y los del sistema anterior quedan como registro. Para crear un índice del estudio (por ejemplo, la tabla de un tribunal), haz clic en **Nuevo índice** y elige el **tipo**:

- **Variación mensual (%)**: el valor es la variación del mes, como el IPCA.
- **Acumulado decreciente (Selic)**: un acumulado que disminuye mes a mes, como la tabla Selic de la Receita Federal; la variación del mes es el valor del mes anterior menos el del mes.
- **Acumulado creciente**: un acumulado que aumenta; la variación es el valor del mes menos el del anterior.
- **Factor (tabla)**: un número índice; la variación es el factor del mes dividido por el del mes anterior, menos 1.

En los contratos brasileños, el reajuste de montos fijos puede aplicarse como máximo una vez al año (Ley 10.192/2001, art. 2, § 1). Cuando el contrato no fija un índice, el Código Civil aplica el IPCA a las deudas vencidas (art. 389, párrafo único, según la Ley 14.905/2024); eso vale para pagos atrasados, no para el reajuste pactado de un honorario fijo.

## Monedas

La lista muestra las monedas del estudio, con el **código** que usan los registros, el **código ISO**, el nombre, el símbolo y los decimales. Solo las monedas activas con código ISO reciben la PTAX. Para agregar una moneda, haz clic en **Nueva moneda**.

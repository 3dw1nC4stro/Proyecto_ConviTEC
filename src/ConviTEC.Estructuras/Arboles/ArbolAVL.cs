using System;
using System.Diagnostics.CodeAnalysis;

namespace ConviTEC.Estructuras;

/// <summary>
/// Árbol AVL: árbol binario de búsqueda que se mantiene balanceado después de cada
/// inserción y eliminación. Es la estructura jerárquica del catálogo (DEC-17).
/// </summary>
/// <remarks>
/// <para>Por qué AVL y no un árbol binario de búsqueda simple: los códigos se generan en orden
/// creciente (SJO-P0001, SJO-P0002, ...). En un BST sin balanceo eso produce una "lista"
/// y cada búsqueda cuesta O(n). El AVL garantiza altura ≤ 1.44·log₂(n), así que
/// buscar, insertar y eliminar cuestan O(log n) siempre.</para>
/// <para>Factor de equilibrio (FE) = altura(izq) − altura(der). Si |FE| &gt; 1 se rota:
/// LL → rotación derecha; RR → rotación izquierda;
/// LR → izquierda en el hijo y derecha en el nodo; RL → derecha en el hijo e izquierda en el nodo.</para>
/// <para>Las claves se comparan con string.CompareOrdinal (byte a byte), no con la comparación
/// cultural: es más rápida y da el mismo orden en cualquier computadora.</para>
/// </remarks>
public sealed class ArbolAVL<T> : IIndice<T>
{
    private NodoAVL<T>? _raiz;
    private int _tamano;

    public int Tamano => _tamano;

    public bool EstaVacio => _tamano == 0;

    /// <summary>Altura total del árbol (0 si está vacío). Solo para pruebas.</summary>
    internal int Altura => AlturaDe(_raiz);

    /// <summary>Clave de la raíz (null si está vacío). Solo para pruebas de rotaciones.</summary>
    internal string? ClaveRaiz => _raiz?.Clave;

    // ======================== INSERTAR ========================

    public bool Insertar(string clave, T valor)
    {
        ValidarClave(clave);
        if (valor is null)
        {
            throw new ArgumentNullException(nameof(valor), "El índice no acepta valores null (SUP-01).");
        }

        bool insertado = false;
        _raiz = InsertarRec(_raiz, clave, valor, ref insertado);
        if (insertado)
        {
            _tamano++; // Solo cuenta si de verdad se insertó (no en duplicados).
        }
        return insertado;
    }

    /// <summary>
    /// Inserta en el subárbol y devuelve la NUEVA raíz de ese subárbol (puede cambiar por una rotación).
    /// Por eso el llamador siempre reasigna: nodo.Izq = InsertarRec(nodo.Izq, ...).
    /// </summary>
    private NodoAVL<T> InsertarRec(NodoAVL<T>? nodo, string clave, T valor, ref bool insertado)
    {
        if (nodo is null)
        {
            insertado = true;
            return new NodoAVL<T>(clave, valor);
        }

        int comparacion = string.CompareOrdinal(clave, nodo.Clave);
        if (comparacion < 0)
        {
            nodo.Izq = InsertarRec(nodo.Izq, clave, valor, ref insertado);
        }
        else if (comparacion > 0)
        {
            nodo.Der = InsertarRec(nodo.Der, clave, valor, ref insertado);
        }
        else
        {
            return nodo; // Clave duplicada: no se modifica nada.
        }

        return Balancear(nodo);
    }

    // ======================== BUSCAR / ACTUALIZAR ========================

    public bool IntentarBuscar(string clave, [MaybeNullWhen(false)] out T valor)
    {
        ValidarClave(clave);
        NodoAVL<T>? nodo = BuscarNodo(clave);
        if (nodo is null)
        {
            valor = default!;
            return false;
        }
        valor = nodo.Valor;
        return true;
    }

    public bool Contiene(string clave)
    {
        ValidarClave(clave);
        return BuscarNodo(clave) is not null;
    }

    public bool Actualizar(string clave, T valor)
    {
        ValidarClave(clave);
        if (valor is null)
        {
            throw new ArgumentNullException(nameof(valor), "El índice no acepta valores null (SUP-01).");
        }

        NodoAVL<T>? nodo = BuscarNodo(clave);
        if (nodo is null)
        {
            return false;
        }
        nodo.Valor = valor; // Cambiar el valor no altera la forma del árbol: no hace falta rebalancear.
        return true;
    }

    /// <summary>Búsqueda iterativa: baja por la izquierda o la derecha según la comparación.</summary>
    private NodoAVL<T>? BuscarNodo(string clave)
    {
        NodoAVL<T>? actual = _raiz;
        while (actual is not null)
        {
            int comparacion = string.CompareOrdinal(clave, actual.Clave);
            if (comparacion == 0)
            {
                return actual;
            }
            actual = comparacion < 0 ? actual.Izq : actual.Der;
        }
        return null;
    }

    // ======================== ELIMINAR ========================

    public bool Eliminar(string clave)
    {
        ValidarClave(clave);
        bool eliminado = false;
        _raiz = EliminarRec(_raiz, clave, ref eliminado);
        if (eliminado)
        {
            _tamano--;
        }
        return eliminado;
    }

    /// <summary>
    /// Tres casos al encontrar la clave:
    /// 1) Hoja: se quita (devuelve null).
    /// 2) Un solo hijo: el hijo ocupa su lugar.
    /// 3) Dos hijos: se copia el sucesor in-order (el menor del subárbol derecho) y se elimina el sucesor.
    /// Al volver de la recursión se rebalancea cada ancestro.
    /// </summary>
    private NodoAVL<T>? EliminarRec(NodoAVL<T>? nodo, string clave, ref bool eliminado)
    {
        if (nodo is null)
        {
            return null; // No existe.
        }

        int comparacion = string.CompareOrdinal(clave, nodo.Clave);
        if (comparacion < 0)
        {
            nodo.Izq = EliminarRec(nodo.Izq, clave, ref eliminado);
        }
        else if (comparacion > 0)
        {
            nodo.Der = EliminarRec(nodo.Der, clave, ref eliminado);
        }
        else
        {
            eliminado = true;

            // Casos 1 y 2: cero o un hijo.
            if (nodo.Izq is null)
            {
                return nodo.Der;
            }
            if (nodo.Der is null)
            {
                return nodo.Izq;
            }

            // Caso 3: dos hijos.
            NodoAVL<T> sucesor = Minimo(nodo.Der);
            nodo.Clave = sucesor.Clave;
            nodo.Valor = sucesor.Valor;
            bool ignorado = false;
            nodo.Der = EliminarRec(nodo.Der, sucesor.Clave, ref ignorado);
        }

        return Balancear(nodo);
    }

    private static NodoAVL<T> Minimo(NodoAVL<T> nodo)
    {
        while (nodo.Izq is not null)
        {
            nodo = nodo.Izq;
        }
        return nodo;
    }

    // ======================== RECORRIDO ========================

    /// <summary>Recorrido in-order (izquierda → nodo → derecha): devuelve los valores ordenados por clave.</summary>
    public ILista<T> EnOrden()
    {
        var resultado = new ListaArreglo<T>();
        EnOrdenRec(_raiz, resultado);
        return resultado;
    }

    private static void EnOrdenRec(NodoAVL<T>? nodo, ILista<T> resultado)
    {
        if (nodo is null)
        {
            return;
        }
        EnOrdenRec(nodo.Izq, resultado);
        resultado.Agregar(nodo.Valor);
        EnOrdenRec(nodo.Der, resultado);
    }

    // ======================== BALANCEO Y ROTACIONES ========================

    /// <summary>Actualiza la altura del nodo y aplica la rotación que corresponda.</summary>
    private static NodoAVL<T> Balancear(NodoAVL<T> nodo)
    {
        ActualizarAltura(nodo);
        int fe = FactorEquilibrio(nodo);

        if (fe > 1)
        {
            // Cargado a la izquierda. Si el hijo izquierdo está cargado a la derecha, es caso LR.
            if (FactorEquilibrio(nodo.Izq!) < 0)
            {
                nodo.Izq = RotarIzquierda(nodo.Izq!);
            }
            return RotarDerecha(nodo); // LL (o segunda mitad de LR).
        }

        if (fe < -1)
        {
            // Cargado a la derecha. Si el hijo derecho está cargado a la izquierda, es caso RL.
            if (FactorEquilibrio(nodo.Der!) > 0)
            {
                nodo.Der = RotarDerecha(nodo.Der!);
            }
            return RotarIzquierda(nodo); // RR (o segunda mitad de RL).
        }

        return nodo;
    }

    /// <summary>
    /// Rotación a la derecha:
    ///       y              x
    ///      / \            / \
    ///     x   C   →      A   y
    ///    / \                / \
    ///   A   B              B   C
    /// </summary>
    private static NodoAVL<T> RotarDerecha(NodoAVL<T> y)
    {
        NodoAVL<T> x = y.Izq!;
        NodoAVL<T>? b = x.Der;

        x.Der = y;
        y.Izq = b;

        // Primero el nodo que quedó ABAJO (y), luego el que quedó ARRIBA (x).
        ActualizarAltura(y);
        ActualizarAltura(x);
        return x;
    }

    /// <summary>
    /// Rotación a la izquierda (espejo de la anterior):
    ///     x                  y
    ///    / \                / \
    ///   A   y      →       x   C
    ///      / \            / \
    ///     B   C          A   B
    /// </summary>
    private static NodoAVL<T> RotarIzquierda(NodoAVL<T> x)
    {
        NodoAVL<T> y = x.Der!;
        NodoAVL<T>? b = y.Izq;

        y.Izq = x;
        x.Der = b;

        ActualizarAltura(x);
        ActualizarAltura(y);
        return y;
    }

    private static int AlturaDe(NodoAVL<T>? nodo) => nodo is null ? 0 : nodo.Altura;

    private static void ActualizarAltura(NodoAVL<T> nodo)
    {
        nodo.Altura = 1 + Math.Max(AlturaDe(nodo.Izq), AlturaDe(nodo.Der));
    }

    private static int FactorEquilibrio(NodoAVL<T> nodo) => AlturaDe(nodo.Izq) - AlturaDe(nodo.Der);

    private static void ValidarClave(string clave)
    {
        if (string.IsNullOrWhiteSpace(clave))
        {
            throw new ArgumentException("La clave no puede ser null ni estar vacía.", nameof(clave));
        }
    }

    // ======================== VERIFICACIÓN (solo pruebas) ========================

    /// <summary>
    /// Verifica las tres propiedades del AVL en todo el árbol: orden de búsqueda,
    /// alturas guardadas correctas y |FE| ≤ 1 en cada nodo.
    /// </summary>
    internal bool EsAVLValido() => Verificar(_raiz) >= 0;

    /// <returns>La altura del subárbol, o -1 si encontró alguna violación.</returns>
    private static int Verificar(NodoAVL<T>? nodo)
    {
        if (nodo is null)
        {
            return 0;
        }

        int alturaIzq = Verificar(nodo.Izq);
        int alturaDer = Verificar(nodo.Der);
        if (alturaIzq < 0 || alturaDer < 0 || Math.Abs(alturaIzq - alturaDer) > 1)
        {
            return -1;
        }
        if (nodo.Izq is not null && string.CompareOrdinal(nodo.Izq.Clave, nodo.Clave) >= 0)
        {
            return -1;
        }
        if (nodo.Der is not null && string.CompareOrdinal(nodo.Der.Clave, nodo.Clave) <= 0)
        {
            return -1;
        }

        int altura = 1 + Math.Max(alturaIzq, alturaDer);
        return altura == nodo.Altura ? altura : -1;
    }
}

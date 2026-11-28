using System;
using System.Text.Json.Serialization;
using ConviTEC.Estructuras;

namespace ConviTEC.Dominio;
public enum EstadoPedido
{
    PENDIENTE_RESERVA = 0,
    PENDIENTE_ENTREGA = 1,
    ENTREGADO = 2
}

public sealed class Pedido
{
    public Pedido(string id, string sedeOrigen, string destino, DateTime fechaCreacion,
                  EstadoPedido estado = EstadoPedido.PENDIENTE_RESERVA)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("El id del pedido es obligatorio.", nameof(id));
        }
        if (string.IsNullOrWhiteSpace(sedeOrigen))
        {
            throw new ArgumentException("La sede de origen es obligatoria.", nameof(sedeOrigen));
        }
        if (string.IsNullOrWhiteSpace(destino))
        {
            throw new ArgumentException("El destino del pedido es obligatorio.", nameof(destino));
        }
        if (fechaCreacion == default)
        {
            throw new ArgumentOutOfRangeException(nameof(fechaCreacion), "La fecha de creación es obligatoria.");
        }
        if (!Enum.IsDefined(typeof(EstadoPedido), estado))
        {
            throw new ArgumentOutOfRangeException(nameof(estado), $"El estado de pedido '{estado}' no es válido.");
        }

        Id = id.Trim();
        SedeOrigen = sedeOrigen.Trim().ToUpperInvariant();
        Destino = destino.Trim();
        // Un pedido es un documento histórico: la hora se guarda siempre en UTC para que no dependa
        // de la zona horaria de la computadora que lo lea (mismo criterio que los mensajes).
        FechaCreacion = DateTime.SpecifyKind(fechaCreacion, DateTimeKind.Utc);
        Estado = estado;
    }

    public string Id { get; }
    public string SedeOrigen { get; }
    public string Destino { get; }
    public DateTime FechaCreacion { get; }
    [JsonInclude]
    public EstadoPedido Estado { get; private set; }
    [JsonInclude]
    public string IdSalida { get; private set; } = string.Empty;
    [JsonInclude]
    public bool EnConflicto { get; private set; }
    [JsonInclude]
    public string MotivoConflicto { get; private set; } = string.Empty;
    [JsonInclude]
    public DetallePedido[] Detalles { get; private set; } = Array.Empty<DetallePedido>();
    public bool EstaVacio => Detalles.Length == 0;
    public void AgregarDetalle(DetallePedido detalle)
    {
        if (detalle is null)
        {
            throw new ArgumentNullException(nameof(detalle));
        }

        DetallePedido[] nuevos = new DetallePedido[Detalles.Length + 1];
        Array.Copy(Detalles, nuevos, Detalles.Length);
        nuevos[Detalles.Length] = detalle;
        Detalles = nuevos;
    }
    public void AgregarDetalles(DetallePedido[] detalles)
    {
        if (detalles is null)
        {
            throw new ArgumentNullException(nameof(detalles));
        }
        for (int i = 0; i < detalles.Length; i++)
        {
            AgregarDetalle(detalles[i]);
        }
    }
    public double CalcularTotal()
    {
        double total = 0;
        for (int i = 0; i < Detalles.Length; i++)
        {
            total += Detalles[i].Subtotal();
        }
        return total;
    }
    public int UnidadesTotales()
    {
        int total = 0;
        for (int i = 0; i < Detalles.Length; i++)
        {
            total += Detalles[i].Cantidad;
        }
        return total;
    }
    public void CambiarEstado(EstadoPedido nuevo)
    {
        if (!Enum.IsDefined(typeof(EstadoPedido), nuevo))
        {
            throw new ArgumentOutOfRangeException(nameof(nuevo), $"El estado de pedido '{nuevo}' no es válido.");
        }
        if (nuevo == Estado)
        {
            return;
        }

        EstadoPedido siguiente = (EstadoPedido)((int)Estado + 1);
        if (nuevo != siguiente)
        {
            throw new InvalidOperationException(
                $"El pedido {Id} no puede pasar de {Estado} a {nuevo}: el siguiente estado es {siguiente}.");
        }

        Estado = nuevo;
    }

    public void MarcarConflicto(string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new ArgumentException("El motivo del conflicto es obligatorio.", nameof(motivo));
        }

        EnConflicto = true;
        MotivoConflicto = motivo.Trim();
    }

    public void AsignarSalida(string idSalida)
    {
        if (string.IsNullOrWhiteSpace(idSalida))
        {
            throw new ArgumentException("El id de la salida es obligatorio.", nameof(idSalida));
        }
        IdSalida = idSalida.Trim();
    }

    public void ReemplazarDetalles(int indice, DetallePedido[] nuevos)
    {
        if (nuevos is null)
        {
            throw new ArgumentNullException(nameof(nuevos));
        }
        if (indice < 0 || indice >= Detalles.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(indice), "La línea que se quiere reemplazar no existe en el pedido.");
        }

        DetallePedido[] resultado = new DetallePedido[Detalles.Length - 1 + nuevos.Length];
        int destino = 0;
        for (int i = 0; i < Detalles.Length; i++)
        {
            if (i == indice)
            {
                continue;
            }
            resultado[destino] = Detalles[i];
            destino++;
        }
        for (int i = 0; i < nuevos.Length; i++)
        {
            if (nuevos[i] is null)
            {
                throw new ArgumentNullException(nameof(nuevos), "Ninguna línea de reemplazo puede ser null.");
            }
            resultado[destino] = nuevos[i];
            destino++;
        }

        Detalles = resultado;
    }
    public string[] SedesParticipantes()
    {
        ILista<string> sedes = new ListaArreglo<string>();
        for (int i = 0; i < Detalles.Length; i++)
        {
            string sede = Detalles[i].SedeProveedora;
            if (!sedes.Contiene(sede))
            {
                sedes.Agregar(sede);
            }
        }
        return sedes.AArreglo();
    }
    public string[] ReservasAceptadas()
    {
        ILista<string> ids = new ListaArreglo<string>();
        for (int i = 0; i < Detalles.Length; i++)
        {
            DetallePedido detalle = Detalles[i];
            if (detalle.EstadoReserva == EstadoReserva.ACEPTADA && detalle.IdReserva.Length > 0)
            {
                ids.Agregar(detalle.IdReserva);
            }
        }
        return ids.AArreglo();
    }
    public bool TodasReservasAceptadas()
    {
        if (Detalles.Length == 0)
        {
            return false;
        }

        for (int i = 0; i < Detalles.Length; i++)
        {
            EstadoReserva estado = Detalles[i].EstadoReserva;
            if (estado != EstadoReserva.ACEPTADA && estado != EstadoReserva.CONFIRMADA)
            {
                return false;
            }
        }
        return true;
    }
    public bool AlgunaReservaLiberada()
    {
        for (int i = 0; i < Detalles.Length; i++)
        {
            EstadoReserva estado = Detalles[i].EstadoReserva;
            if (estado == EstadoReserva.RECHAZADA || estado == EstadoReserva.LIBERADA || estado == EstadoReserva.EXPIRADA)
            {
                return true;
            }
        }
        return false;
    }

    public override string ToString() =>
        $"{Id} ({SedeOrigen} -> {Destino}) {Estado} | {Detalles.Length} línea(s) | total {CalcularTotal():0.00}";
}

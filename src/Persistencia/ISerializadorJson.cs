namespace Persistencia;
public interface ISerializadorJson
{
    string Serializar<T>(T valor);
    T Deserializar<T>(string json);
    T[] DeserializarArreglo<T>(string json);
    string SerializarArreglo<T>(T[] elementos);
}

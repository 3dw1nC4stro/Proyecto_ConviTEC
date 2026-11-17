using System;

namespace Nucleo;
public interface IMapaTiposJson
{    bool Contiene(string nombreTipo);
    Type Resolver(string nombreTipo);
    string NombreDe(Type tipo);
}

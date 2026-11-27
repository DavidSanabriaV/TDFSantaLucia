using TDFSantaLucia.Models;
using TDFSantaLucia.Repositories;

namespace TDFSantaLucia.Services
{
    public class ExpedienteService : IExpedienteService
    {
        private readonly IExpedienteRepository _repository;
        private readonly IClienteRepository _clienteRepo;

        public ExpedienteService(IExpedienteRepository repository, IClienteRepository clienteRepo)
        {
            _repository = repository;
            _clienteRepo = clienteRepo;
        }

        public List<Expediente> ObtenerTodos()
            => _repository.ObtenerTodos();

        public Expediente? ObtenerDetalle(int id)
            => _repository.ObtenerPorId(id);

        public List<Expediente> ObtenerPorCliente(int clienteId)
            => _repository.ObtenerPorCliente(clienteId);

        public (bool exito, string? error) CrearExpediente(Expediente expediente)
        {
            // No se puede crear un expediente para un cliente inactivo
            var cliente = _clienteRepo.ObtenerPorId(expediente.Cliente_Id);
            if (cliente == null)
                return (false, "El cliente no existe");

            if (cliente.Usuario == null || !cliente.Usuario.Estado)
                return (false, "No se puede crear un expediente para un cliente inactivo");

            expediente.Descripcion = expediente.Descripcion?.Trim();
            expediente.Fecha_Creacion = DateTime.Now;
            expediente.Fecha_Actualizacion = DateTime.Now;

            _repository.Agregar(expediente);
            return (true, null);
        }

        public (bool exito, string? error) ActualizarExpediente(int id, Expediente expediente)
        {
            var existente = _repository.ObtenerPorId(id);
            if (existente == null)
                return (false, "El expediente no existe");

            // Si se cambia de cliente, el nuevo debe estar activo
            if (expediente.Cliente_Id != existente.Cliente_Id)
            {
                var cliente = _clienteRepo.ObtenerPorId(expediente.Cliente_Id);
                if (cliente == null)
                    return (false, "El cliente no existe");

                if (cliente.Usuario == null || !cliente.Usuario.Estado)
                    return (false, "No se puede asignar un expediente a un cliente inactivo");
            }

            existente.Descripcion = expediente.Descripcion?.Trim();
            existente.Cliente_Id = expediente.Cliente_Id;
            existente.Empleado_Id = expediente.Empleado_Id;
            existente.Fecha_Actualizacion = DateTime.Now;

            _repository.Actualizar(existente);
            return (true, null);
        }

        public (bool exito, string? error) EliminarExpediente(int id)
        {
            var expediente = _repository.ObtenerPorId(id);
            if (expediente == null)
                return (false, "El expediente no existe");

            if (expediente.RecetasMedicas.Any())
                return (false, $"No se puede eliminar porque tiene {expediente.RecetasMedicas.Count} receta(s) médica(s) asociada(s)");

            _repository.Eliminar(id);
            return (true, null);
        }
    }
}
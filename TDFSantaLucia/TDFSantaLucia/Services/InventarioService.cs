using TDFSantaLucia.Models;
using TDFSantaLucia.Repositories;

namespace TDFSantaLucia.Services
{
    public class InventarioService : IInventarioService
    {
        private readonly IInventarioRepository _repo;
        private readonly IProductoRepository _productoRepo;
        private readonly IMovimientoInventarioRepository _movimientoRepo;

        public InventarioService(
            IInventarioRepository repo,
            IProductoRepository productoRepo,
            IMovimientoInventarioRepository movimientoRepo)
        {
            _repo = repo;
            _productoRepo = productoRepo;
            _movimientoRepo = movimientoRepo;
        }

        public List<Inventario> ObtenerTodos()
            => _repo.ObtenerTodos();

        public Inventario? ObtenerPorId(int id)
            => _repo.ObtenerPorId(id);

        public List<Inventario> ObtenerPorProducto(int productoId)
            => _repo.ObtenerPorProducto(productoId);

        public List<Inventario> ObtenerStockBajo()
            => _repo.ObtenerStockBajo();

        public List<Inventario> ObtenerProximosAVencer(int diasAlerta = 30)
            => _repo.ObtenerProximosAVencer(diasAlerta);

        public int ContarStockBajo()
            => _repo.ObtenerStockBajo().Count;

        public int ContarProximosAVencer(int diasAlerta = 30)
            => _repo.ObtenerProximosAVencer(diasAlerta).Count;

        public List<Producto> ObtenerProductos()
            => _productoRepo.ObtenerTodos();

        public (bool exito, string? error) Crear(Inventario inventario)
        {
            var producto = _productoRepo.ObtenerPorId(inventario.Producto_Id);
            if (producto == null)
                return (false, "El producto seleccionado no existe.");

            if (!string.IsNullOrWhiteSpace(inventario.Numero_Lote) &&
                _repo.ExisteNumeroLote(inventario.Numero_Lote.Trim()))
                return (false, "Ya existe un lote con ese numero.");

            if (inventario.Cantidad_Disponible <= 0)
                return (false, "La cantidad disponible no puede ser negativa.");

            if (inventario.Cantidad_Minima < 0)
                return (false, "La cantidad minima no puede ser negativa.");

            if (inventario.Fecha_Vencimiento <= DateTime.Today)
                return (false, "La fecha de vencimiento debe ser futura.");

            if (inventario.Fecha_Ingreso > DateTime.Today)
                return (false, "La fecha de ingreso no puede ser futura.");

            if (inventario.Fecha_Vencimiento.Date <= inventario.Fecha_Ingreso.Date)
                return (false, "La fecha de vencimiento debe ser posterior a la fecha de ingreso.");

            inventario.Numero_Lote = inventario.Numero_Lote?.Trim();
            inventario.Proveedor = inventario.Proveedor?.Trim();
            inventario.Estado = true;

            _repo.Agregar(inventario);

            if (inventario.Cantidad_Disponible > 0)
            {
                _movimientoRepo.Agregar(new MovimientoInventario
                {
                    Tipo_Movimiento = "ENTRADA",
                    Cantidad = inventario.Cantidad_Disponible,
                    Descripcion = "Ingreso de lote",
                    Fecha_Movimiento = DateTime.Now,
                    Producto_Id = inventario.Producto_Id,
                    Inventario_Id = inventario.Inventario_Id
                });
                _movimientoRepo.GuardarCambios();
            }

            if (!producto.Estado && inventario.Cantidad_Disponible > 0)
            {
                producto.Estado = true;
                _productoRepo.Actualizar(producto);
            }

            return (true, null);
        }

        public (bool exito, string? error) Actualizar(int id, Inventario inventario)
        {
            var existente = _repo.ObtenerPorId(id);
            if (existente == null)
                return (false, "El lote de inventario no existe.");

            var cantidadAnterior = existente.Cantidad_Disponible;

            var producto = _productoRepo.ObtenerPorId(inventario.Producto_Id);
            if (producto == null)
                return (false, "El producto seleccionado no existe.");

            if (!string.IsNullOrWhiteSpace(inventario.Numero_Lote) &&
                _repo.ExisteNumeroLoteEnOtro(inventario.Numero_Lote.Trim(), id))
                return (false, "Ya existe otro lote con ese número.");

            if (inventario.Cantidad_Disponible < 0)
                return (false, "La cantidad disponible no puede ser negativa.");

            if (inventario.Cantidad_Minima < 0)
                return (false, "La cantidad mínima no puede ser negativa.");

            if (inventario.Fecha_Vencimiento <= DateTime.Today)
                return (false, "La fecha de vencimiento debe ser futura.");

            if (inventario.Fecha_Ingreso > DateTime.Today)
                return (false, "La fecha de ingreso no puede ser futura.");

            if (inventario.Fecha_Vencimiento.Date <= inventario.Fecha_Ingreso.Date)
                return (false, "La fecha de vencimiento debe ser posterior a la fecha de ingreso.");

            existente.Producto_Id = inventario.Producto_Id;
            existente.Cantidad_Disponible = inventario.Cantidad_Disponible;
            existente.Cantidad_Minima = inventario.Cantidad_Minima;
            existente.Fecha_Vencimiento = inventario.Fecha_Vencimiento;
            existente.Fecha_Ingreso = inventario.Fecha_Ingreso;
            existente.Numero_Lote = inventario.Numero_Lote?.Trim();
            existente.Proveedor = inventario.Proveedor?.Trim();
            existente.Estado = inventario.Estado;

            _repo.Actualizar(existente);

            var diferencia = inventario.Cantidad_Disponible - cantidadAnterior;
            if (diferencia != 0)
            {
                _movimientoRepo.Agregar(new MovimientoInventario
                {
                    Tipo_Movimiento = diferencia > 0 ? "ENTRADA" : "SALIDA",
                    Cantidad = Math.Abs(diferencia),
                    Descripcion = "Ajuste manual de lote",
                    Fecha_Movimiento = DateTime.Now,
                    Producto_Id = inventario.Producto_Id,
                    Inventario_Id = existente.Inventario_Id
                });
                _movimientoRepo.GuardarCambios();
            }

            var tieneStock = _repo.ObtenerPorProducto(inventario.Producto_Id)
                .Any(i => i.Estado && i.Cantidad_Disponible > 0);

            if (tieneStock && !producto.Estado)
            {
                producto.Estado = true;
                _productoRepo.Actualizar(producto);
            }
            else if (!tieneStock && producto.Estado)
            {
                producto.Estado = false;
                _productoRepo.Actualizar(producto);
            }

            return (true, null);
        }

        public (bool exito, string? error) CambiarEstado(int id, bool nuevoEstado)
        {
            var inventario = _repo.ObtenerPorId(id);
            if (inventario == null)
                return (false, "El lote de inventario no existe.");

            if (inventario.Estado == nuevoEstado)
                return (false, nuevoEstado
                    ? "El lote ya se encuentra activo."
                    : "El lote ya se encuentra inactivo.");

            if (!nuevoEstado && inventario.Cantidad_Disponible > 0)
                return (false, $"No se puede desactivar un lote con {inventario.Cantidad_Disponible} unidades disponibles. Primero vacie el stock.");

            var productoId = inventario.Producto_Id;
            _repo.CambiarEstado(id, nuevoEstado);

            var lotesConStock = _repo.ObtenerPorProducto(productoId)
                .Any(i => i.Estado && i.Cantidad_Disponible > 0);

            var producto = _productoRepo.ObtenerPorId(productoId);
            if (producto != null)
            {
                if (lotesConStock && !producto.Estado)
                {
                    producto.Estado = true;
                    _productoRepo.Actualizar(producto);
                }
                else if (!lotesConStock && producto.Estado)
                {
                    producto.Estado = false;
                    _productoRepo.Actualizar(producto);
                }
            }

            return (true, null);
        }
    }
}
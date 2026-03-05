using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using UTMMARKET.Application;
using UTMMARKET.Infrastructure; // Para AddInfrastructure
using UTMMARKET.Core.UseCases;
using UTMMARKET.Core.Repositories; // Reusing SaleFilter domain object
using UTMMARKET.Core.Entities;

// UTMMARKET - CLI UX Orchestrator (.NET 9 Optimized)

var builder = Host.CreateApplicationBuilder(args);

// Registro de Capas (DI)
builder.Services.AddInfrastructure();
builder.Services.AddApplication();

using var host = builder.Build();

bool exit = false;

Console.Clear();
Console.WriteLine("""
    ***************************************************
    *           UTMMARKET - GESTIÓN CORE v1.0         *
    *      Optimizado para .NET Core & Native AOT     *
    ***************************************************
    """);

while (!exit)
{
    Console.WriteLine("""

    MENÚ PRINCIPAL:
    1. Listar todos los productos
    2. Buscar producto por ID
    3. Registrar nuevo producto
    4. Salir
    5. Alertas de Stock Bajo
    6. Consultar ventas por rango de fechas
    7. Registrar venta
    8. Registrar nuevo cliente
    9. Buscar cliente por email
    10. Listar todos los clientes y su historial
    """);

    Console.Write("\nSeleccione una opción: ");
    var option = Console.ReadLine();

    using var scope = host.Services.CreateScope();
    
    try
    {
        switch (option)
        {
            case "1":
                await HandleListProducts(scope.ServiceProvider.GetRequiredService<IGetAllProductsUseCase>());
                break;
            case "2":
                await HandleSearchById(scope.ServiceProvider.GetRequiredService<IGetProductByIdUseCase>());
                break;
            case "3":
                await HandleCreateProduct(scope.ServiceProvider.GetRequiredService<ICreateProductUseCase>());
                break;
            case "4":
                exit = true;
                Console.WriteLine("Cerrando sistema...");
                break;
            case "5":
                await HandleLowStockAlert(scope.ServiceProvider.GetRequiredService<ILowStockAlertUseCase>());
                break;
            case "6":
                await HandleSalesByDateRange(scope.ServiceProvider.GetRequiredService<IFetchSalesByFilterUseCase>());
                break;
            case "7":
                await HandleCreateSale(
                    scope.ServiceProvider.GetRequiredService<ICreateSaleUseCase>(),
                    scope.ServiceProvider.GetRequiredService<IGetProductByIdUseCase>());
                break;
            case "8":
                await HandleCreateCustomer(scope.ServiceProvider.GetRequiredService<ICreateCustomerUseCase>());
                break;
            case "9":
                await HandleSearchCustomerByEmail(scope.ServiceProvider.GetRequiredService<IFetchCustomerByEmailUseCase>());
                break;
            case "10":
                await HandleListCustomersWithHistory(scope.ServiceProvider.GetRequiredService<IFetchAllCustomersWithHistoryUseCase>());
                break;
            default:
                Console.WriteLine("Opción no válida.");
                break;
        }
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"\n[ERROR]: {ex.Message}");
        Console.ResetColor();
    }
}

#region Handlers de UI

async Task HandleLowStockAlert(ILowStockAlertUseCase useCase)
{
    int threshold = ConsoleUIHelper.ReadInt("Ingrese el umbral de stock (e.g., 5)");
    Console.WriteLine($"\n--- PRODUCTOS CON STOCK <= {threshold} ---");
    Console.WriteLine("| ID  | SKU        | PRODUCTO           | STOCK |");
    Console.WriteLine("|-----|------------|--------------------|-------|");

    int count = 0;
    await foreach (var product in useCase.GetLowStockProductsAsync(threshold))
    {
        Console.WriteLine($"| {product.ProductID,-3} | {product.SKU,-10} | {product.Name,-18} | {product.Stock,5} |");
        count++;
    }

    if (count == 0)
        Console.WriteLine("No se encontraron productos bajo el umbral.");
    
    Console.WriteLine($"Total: {count} productos críticos.");
}

async Task HandleSalesByDateRange(IFetchSalesByFilterUseCase useCase)
{
    Console.WriteLine("\n--- CONSULTA DE VENTAS POR RANGO DE FECHAS ---");
    var startDate = ConsoleUIHelper.ReadDate("Fecha de Inicio");
    var endDate = ConsoleUIHelper.ReadDate("Fecha de Fin");

    var filter = new SaleFilter 
    { 
        StartDate = startDate, 
        EndDate = endDate.AddDays(1).AddSeconds(-1) // Hasta el final del día
    };

    Console.WriteLine("\n| Folio       | Fecha               | Artículos | Total      |");
    Console.WriteLine("|-------------|---------------------|-----------|------------|");

    int count = 0;
    decimal totalGeneral = 0;

    await foreach (var sale in useCase.ExecuteAsync(filter))
    {
        Console.WriteLine($"| {sale.Folio,-11} | {sale.SaleDate,-19:g} | {sale.TotalItems,9} | {sale.TotalSale,10:C2} |");
        count++;
        totalGeneral += sale.TotalSale;
    }

    if (count == 0)
    {
        Console.WriteLine("| Sin resultados para el período seleccionado.               |");
    }
    
    Console.WriteLine("|-------------|---------------------|-----------|------------|");
    Console.WriteLine($"Total de Ventas: {count} | Gran Total: {totalGeneral:C2}");
}

async Task HandleCreateSale(ICreateSaleUseCase useCase, IGetProductByIdUseCase productUseCase)
{
    Console.WriteLine("\n--- REGISTRO DE NUEVA VENTA ---");
    
    // El Folio se suele generar automáticamente en el repo o capa de negocio,
    // pero la entidad Sale pide uno en el constructor.
    // Usaremos un folio temporal con timestamp.
    var sale = new Sale(0, $"V-{DateTime.Now:yyyyMMddHHmmss}");
    bool addingProducts = true;

    while (addingProducts)
    {
        int productId = ConsoleUIHelper.ReadInt("Ingrese el ID del producto (0 para finalizar)");
        if (productId == 0) break;

        var product = await productUseCase.ExecuteAsync(productId);
        if (product is null)
        {
            Console.WriteLine($"Producto con ID {productId} no encontrado.");
            continue;
        }

        Console.WriteLine($"Producto: {product.Name} | Precio: {product.Price:C2} | Stock: {product.Stock}");
        int qty = ConsoleUIHelper.ReadInt("Cantidad", 1);

        if (qty > product.Stock)
        {
            Console.WriteLine($"Stock insuficiente. Solo hay {product.Stock} disponibles.");
            continue;
        }

        try
        {
            sale.AddDetail(product, qty);
            Console.WriteLine($">> Agregado: {product.Name} x{qty} = {product.Price * qty:C2}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error al agregar detalle: {ex.Message}");
        }

        Console.Write("¿Agregar otro producto? (s/n): ");
        if (Console.ReadLine()?.ToLower() != "s") addingProducts = false;
    }

    if (sale.Details.Count == 0)
    {
        Console.WriteLine("No se agregaron productos. Venta cancelada.");
        return;
    }

    Console.WriteLine($"\nTotal a pagar: {sale.TotalSale:C2}");
    Console.Write("¿Confirmar venta? (s/n): ");
    if (Console.ReadLine()?.ToLower() == "s")
    {
        var createdSale = await useCase.ExecuteAsync(sale);
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"\n[ÉXITO] Venta registrada con Folio: {createdSale.Folio}");
        Console.ResetColor();
    }
    else
    {
        Console.WriteLine("Venta cancelada.");
    }
}

async Task HandleCreateCustomer(ICreateCustomerUseCase useCase)
{
    Console.WriteLine("\n--- REGISTRO DE NUEVO CLIENTE ---");
    var fullName = ConsoleUIHelper.ReadString("Nombre Completo");
    var email = ConsoleUIHelper.ReadString("Email del Cliente");

    try
    {
        var customer = new Customer(0, fullName) { Email = email };
        await useCase.ExecuteAsync(customer);
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("\n[ÉXITO] Cliente registrado exitosamente.");
        Console.ResetColor();
    }
    catch (ArgumentException ex)
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine($"\n[AVISO]: {ex.Message}");
        Console.ResetColor();
    }
}

async Task HandleSearchCustomerByEmail(IFetchCustomerByEmailUseCase useCase)
{
    var email = ConsoleUIHelper.ReadString("Ingrese el Email del cliente a buscar");
    var customer = await useCase.ExecuteAsync(email);

    if (customer is not null)
    {
        Console.WriteLine($"""
        -------------------------------------------
        ID:     {customer.CustomerId}
        Nombre: {customer.FullName}
        Email:  {customer.Email}
        Activo: {(customer.IsActive ? "Sí" : "No")}
        -------------------------------------------
        """);
    }
    else
    {
        Console.WriteLine($"No se encontró ningún cliente con el email '{email}'.");
    }
}

async Task HandleListCustomersWithHistory(IFetchAllCustomersWithHistoryUseCase useCase)
{
    Console.WriteLine("\n--- LISTADO DE CLIENTES Y SU HISTORIAL DE COMPRAS ---");
    
    int customerCount = 0;
    await foreach (var history in useCase.ExecuteAsync())
    {
        customerCount++;
        var c = history.Customer;
        Console.WriteLine($"""
        
        [CLIENTE #{c.CustomerId}] {c.FullName} ({c.Email})
        Estatus: {(c.IsActive ? "Activo" : "Inactivo")}
        ----------------------------------------------------------------------
        """);

        if (history.Sales.Count == 0)
        {
            Console.WriteLine("Sin historial de compras.");
        }
        else
        {
            Console.WriteLine("| Folio       | Fecha               | Artículos | Total      | Estatus    |");
            Console.WriteLine("|-------------|---------------------|-----------|------------|------------|");
            foreach (var s in history.Sales)
            {
                Console.WriteLine($"| {s.Folio,-11} | {s.SaleDate,-19:g} | {s.TotalItems,9} | {s.TotalSale,10:C2} | {s.Status,-10} |");
            }
        }
        Console.WriteLine("----------------------------------------------------------------------");
    }

    if (customerCount == 0)
    {
        Console.WriteLine("No hay clientes registrados en el sistema.");
    }
    else
    {
        Console.WriteLine($"Total: {customerCount} clientes listados.");
    }
}

async Task HandleListProducts(IGetAllProductsUseCase useCase)
{
    Console.WriteLine("\nCargando catálogo de productos...");
    int count = 0;
    await foreach (var product in useCase.ExecuteAsync())
    {
        ConsoleUIHelper.DisplayProduct(product);
        count++;
    }
    Console.WriteLine($"Total: {count} productos encontrados.");
}

async Task HandleSearchById(IGetProductByIdUseCase useCase)
{
    int id = ConsoleUIHelper.ReadInt("Ingrese el ID del producto");
    var product = await useCase.ExecuteAsync(id);

    if (product is not null)
        ConsoleUIHelper.DisplayProduct(product);
    else
        Console.WriteLine($"No se encontró ningún producto con ID {id}.");
}

async Task HandleCreateProduct(ICreateProductUseCase useCase)
{
    var newProduct = ConsoleUIHelper.CaptureNewProduct();
    var created = await useCase.ExecuteAsync(newProduct);
    
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("\n[ÉXITO] Producto registrado exitosamente.");
    Console.ResetColor();
    ConsoleUIHelper.DisplayProduct(created);
}

#endregion

using System.Formats.Asn1;
using System.Text.Json;
using _06_rest_api.Models;

namespace _06_rest_api.Middlewares;

public class ProductsMiddleware
{
    private readonly RequestDelegate next;
    private readonly JsonSerializerOptions jsonOptions;
    private readonly string dataFilePath;

    public ProductsMiddleware(RequestDelegate next, JsonSerializerOptions jsonOptions, string dataFilePath)
    {
        this.next = next;
        this.jsonOptions = jsonOptions;
        this.dataFilePath = dataFilePath;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        var req = ctx.Request;
        var res = ctx.Response;
        var path = req.Path;
        var method = req.Method;

        if (path.StartsWithSegments("/products"))
        {
            try
            {
                List<Product> products = await LoadProductsAsync();

                switch (method)
                {
                    case "GET" when path.Value == "/products":
                        await GetAllProductsAsync(res, products);
                        break;

                    case "GET" when path.Value?.StartsWith("/products") == true:
                        await GetProductByIdAsync(res, path, products);
                        break;

                    case "POST" when path.Value == "/products":
                        await CreateProductAsync(req, res, products);
                        break;

                    case "PUT" when path.Value?.StartsWith("/products") == true:
                        await UpdateProductAsync(req, res, path, products);
                        break;

                    case "PATCH" when path.Value?.StartsWith("/products") == true:
                        await PatchProductAsync(req, res, path, products);
                        break;

                    case "DELETE" when path.Value?.StartsWith("/products") == true:
                        await DeleteProductAsync(res, path, products);
                        break;
                }
            }
            catch (Exception)
            {
                throw;
            }
        }
    }

    private async Task<List<Product>> LoadProductsAsync()
    {
        await using var stream = File.OpenRead(dataFilePath);
        return await JsonSerializer.DeserializeAsync<List<Product>>(stream, jsonOptions)
            ?? new List<Product>();
    }

    private async Task SaveProductsAsync(List<Product> products)
    {
        await using var stream = File.Create(dataFilePath);
        await JsonSerializer.SerializeAsync(stream, products, jsonOptions);
    }

    private async Task GetAllProductsAsync(HttpResponse res, List<Product> products)
    {
        await res.WriteAsJsonAsync(products, jsonOptions);
    }

    private async Task GetProductByIdAsync(HttpResponse res, PathString path, List<Product> products)
    {
        int? id = ExtractIdFromPath(path);
        if (id.HasValue && products.FirstOrDefault(p => p.Id == id) is Product product)
        {
            await res.WriteAsJsonAsync(product, jsonOptions);
            return;
        }

        res.StatusCode = StatusCodes.Status404NotFound;
        await res.WriteAsync("Product not found");
    }

    private async Task CreateProductAsync(HttpRequest req, HttpResponse res, List<Product> products)
    {
        Product? p = await req.ReadFromJsonAsync<Product>(jsonOptions);

        if (p is null || string.IsNullOrWhiteSpace(p.Name) || p.Price <= 0)
        {
            res.StatusCode = StatusCodes.Status400BadRequest;
            await res.WriteAsync("Product data is invalid");
            return;
        }

        p.Id = products.Any() ? products.Max(prod => prod.Id) + 1 : 101;
        products.Add(p);
        await SaveProductsAsync(products);

        res.StatusCode = StatusCodes.Status201Created;
        await res.WriteAsJsonAsync(p, jsonOptions);
    }

    private async Task UpdateProductAsync(HttpRequest req, HttpResponse res, PathString path, List<Product> products)
    {
        int? id = ExtractIdFromPath(path);
        if (!id.HasValue)
        {
            res.StatusCode = StatusCodes.Status404NotFound;
            await res.WriteAsync("Product not found or invalid id");
            return;
        }

        var existing = products.FirstOrDefault(p => p.Id == id);
        if (existing is null)
        {
            res.StatusCode = StatusCodes.Status404NotFound;
            await res.WriteAsync("Product not found");
            return;
        }

        var updated = await req.ReadFromJsonAsync<Product>(jsonOptions);

        if (updated is null || string.IsNullOrWhiteSpace(updated.Name) || updated.Price <= 0)
        {
            res.StatusCode = StatusCodes.Status400BadRequest;
            await res.WriteAsync("Invalid product data");
            return;
        }

        existing.Name = updated.Name;
        existing.Price = updated.Price;
        existing.Stock = updated.Stock;
        existing.Category = updated.Category;

        await SaveProductsAsync(products);
        res.StatusCode = StatusCodes.Status204NoContent;
    }


    // ---------------------------
    //       PATCH
    // ---------------------------
    private async Task PatchProductAsync(HttpRequest req, HttpResponse res, PathString path, List<Product> products)
    {
        int? id = ExtractIdFromPath(path);

        if (!id.HasValue)
        {
            res.StatusCode = 404;
            await res.WriteAsync("Invalid id");
            return;
        }

        var product = products.FirstOrDefault(p => p.Id == id);
        if (product is null)
        {
            res.StatusCode = 404;
            await res.WriteAsync("Product not found");
            return;
        }

        var patchData = await req.ReadFromJsonAsync<Dictionary<string, object>>(jsonOptions);
        if (patchData == null)
        {
            res.StatusCode = 400;
            await res.WriteAsync("Invalid PATCH body");
            return;
        }

        if (patchData.ContainsKey("Name"))
            product.Name = patchData["Name"]?.ToString();

        if (patchData.ContainsKey("Price") && decimal.TryParse(patchData["Price"]?.ToString(), out var price))
            product.Price = price;

        if (patchData.ContainsKey("Stock") && int.TryParse(patchData["Stock"]?.ToString(), out var stock))
            product.Stock = stock;

        if (patchData.ContainsKey("Category"))
            product.Category = patchData["Category"]?.ToString();


        await SaveProductsAsync(products);
        res.StatusCode = 200;
        await res.WriteAsJsonAsync(product, jsonOptions);
    }


    // ---------------------------
    //       DELETE
    // ---------------------------
    private async Task DeleteProductAsync(HttpResponse res, PathString path, List<Product> products)
    {
        int? id = ExtractIdFromPath(path);

        if (!id.HasValue)
        {
            res.StatusCode = 404;
            await res.WriteAsync("Invalid id");
            return;
        }

        var product = products.FirstOrDefault(p => p.Id == id);
        if (product is null)
        {
            res.StatusCode = 404;
            await res.WriteAsync("Product not found");
            return;
        }

        products.Remove(product);
        await SaveProductsAsync(products);

        res.StatusCode = 204;
    }


    private int? ExtractIdFromPath(string path)
    {
        var segments = path.Split('/');
        if (segments.Length == 3 && int.TryParse(segments[2], out int id))
            return id;

        return null;
    }
}

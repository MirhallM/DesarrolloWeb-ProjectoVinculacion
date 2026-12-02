using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace backend.Images;

/// <summary>
/// Impide que MVC lea el formulario por su cuenta antes de la acción. Sin esto, <c>FormValueProviderFactory</c> lee el
/// cuerpo completo para enlazar parámetros (aunque la acción no reciba ninguno del formulario) y, si el cuerpo llega
/// cortado, <c>[ApiController]</c> responde un 400 genérico. Con el atributo, la acción lee el formulario con
/// <c>Request.ReadFormAsync</c> y decide la respuesta: 413 si es demasiado grande, 400 <c>image-corrupt</c> si llegó cortado.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class DisableFormValueModelBindingAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var factories = context.ValueProviderFactories;
        factories.RemoveType<FormValueProviderFactory>();
        factories.RemoveType<FormFileValueProviderFactory>();
        factories.RemoveType<JQueryFormValueProviderFactory>();
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}

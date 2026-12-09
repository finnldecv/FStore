using FluentValidation;

namespace FStore.Catalog.Application.Features.Products.Commands;

public static class ImageUrlRules
{
  public const int MaxLength = 2048;

  /// <summary>Empty/null, or an absolute http(s) URL up to 2048 characters.</summary>
  public static IRuleBuilderOptions<T, string?> MustBeValidImageUrl<T>(this IRuleBuilder<T, string?> rule) =>
    rule
      .MaximumLength(MaxLength)
      .Must(url => string.IsNullOrWhiteSpace(url) || IsHttpUrl(url))
      .WithMessage("Image URL must be an absolute http or https URL.");

  private static bool IsHttpUrl(string url) =>
    Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) &&
    (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}

using FluentValidation;

namespace FStore.Catalog.Application.Features.Products.Commands;

public static class ImageUrlRules
{
  public const int MaxLength = 2048;

  /// <summary>
  /// Empty/null, or an absolute http(s) URL up to 2048 characters, on one of the allowed origins when
  /// <paramref name="options"/> lists any.
  /// </summary>
  public static IRuleBuilderOptions<T, string?> MustBeValidImageUrl<T>(
    this IRuleBuilder<T, string?> rule, ProductImageOptions options) =>
    rule
      .MaximumLength(MaxLength)
      .Must(url => string.IsNullOrWhiteSpace(url) || IsHttpUrl(url, out _))
      .WithMessage("Image URL must be an absolute http or https URL.")
      .Must(url => string.IsNullOrWhiteSpace(url) || !IsHttpUrl(url, out var uri) || options.IsAllowed(uri!))
      .WithMessage("Image URL host is not allowed.");

  private static bool IsHttpUrl(string url, out Uri? uri) =>
    Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri) &&
    (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}

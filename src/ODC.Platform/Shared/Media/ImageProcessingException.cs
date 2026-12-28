using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Shared.Media;

/// <summary>
/// An image the server did not process: the queue of encodings stayed full (<see cref="Busy"/>), the processing service
/// does not work (<see cref="Unavailable"/>), or the image has more
/// pixels than the server decodes or took longer than the deadline of one image (a picture too large or too complex).
/// </summary>
public sealed class ImageProcessingException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ImageProcessingException"/> class.
    /// </summary>
    public ImageProcessingException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ImageProcessingException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    public ImageProcessingException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ImageProcessingException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public ImageProcessingException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Gets a value indicating whether the image waited too long for its turn (try again later), rather than being
    /// too large or taking too long itself.
    /// </summary>
    public bool Busy { get; init; }

    /// <summary>
    /// Gets a value indicating whether the service that encodes the images did not work: nothing is known of the image.
    /// </summary>
    public bool Unavailable { get; init; }

    /// <summary>
    /// The error the person sees: 503 <c>processing_unavailable</c> or <c>image_busy</c>, or 400 <c>image_too_complex</c>.
    /// </summary>
    /// <returns>The error.</returns>
    public Error ToError() => ToError(null);

    /// <summary>
    /// The error the person sees, naming the file among several of one upload (review R3-D04: a message with ten photos
    /// was refused without a word on which of them to shrink).
    /// </summary>
    /// <param name="fileName">The name the person gave the file, or <see langword="null"/> when the upload is one image.</param>
    /// <returns>The error.</returns>
    public Error ToError(string? fileName)
    {
        if (Unavailable)
        {
            return ProcessingErrors.Unavailable();
        }

        if (Busy)
        {
            return new Error("image_busy", Texts.T("Сервер зараз обробляє багато зображень. Спробуйте ще раз за хвилину."), ErrorType.Unavailable);
        }

        if (string.IsNullOrWhiteSpace(fileName))
        {
            return Error.Validation(Texts.T("Зображення надто велике або складне для обробки. Зменшіть його й спробуйте ще раз."), "image_too_complex");
        }

        return Error.Validation(Texts.T("Зображення «{0}» надто велике або складне для обробки. Зменшіть його й спробуйте ще раз.", fileName), "image_too_complex");
    }
}

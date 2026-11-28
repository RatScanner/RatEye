using System;
using System.Drawing;
using System.IO;
using System.Linq;
using OpenCvSharp;
using OpenCvSharp.Extensions;
using RatStash;
using Tesseract;

namespace RatEye.Processing
{
	/// <summary>
	/// Represents an inspection view
	/// </summary>
	public class Inspection
	{
		private readonly Config _config;
		private readonly Bitmap _image;

		private Config.Path PathConfig => _config.PathConfig;
		private Config.Processing ProcessingConfig => _config.ProcessingConfig;
		private Config.Processing.Inspection InspectionConfig => ProcessingConfig.InspectionConfig;

		// Backing property fields
		private Vector2 _markerPosition;
		private float _markerConfidence;
		private string _title = "";

		/// <summary>
		/// Position of the marker in the given image
		/// </summary>
		/// <remarks><see langword="null"/> if no marker above threshold found</remarks>
		public Vector2 MarkerPosition
		{
			get
			{
				SatisfyState(State.SearchedMarker);
				return _markerPosition;
			}
			private set => _markerPosition = value;
		}

		/// <summary>
		/// The confidence that the image contains a marker
		/// </summary>
		public float MarkerConfidence
		{
			get
			{
				SatisfyState(State.SearchedMarker);
				return _markerConfidence;
			}
			private set => _markerConfidence = value;
		}

		/// <summary>
		/// <see langword="true"/> if the provided image contains a marker above the threshold
		/// </summary>
		public bool ContainsMarker => MarkerConfidence >= InspectionConfig.MarkerThreshold;

		/// <summary>
		/// Title of the inspection window
		/// <para>The title which is to the right of the marker</para>
		/// </summary>
		public string Title
		{
			get
			{
				SatisfyState(State.ScannedTitle);
				return _title;
			}
			private set => _title = value;
		}

		/// <summary>
		/// Detected item, or <see langword="null"/> when no title was read
		/// </summary>
		public Item Item
		{
			get
			{
				SatisfyState(State.ScannedTitle);
				return GetItem();
			}
		}

		/// <summary>
		/// The path to the icon of the detected item
		/// </summary>
		public string IconPath => _config.IconManager.GetIconPath(Item, new ItemExtraInfo());

		/// <summary>
		/// Constructor for inspection view processing object
		/// </summary>
		/// <param name="image">Image of the inspection view which will be processed</param>
		/// <param name="config">The config to use for this instance</param>
		/// <remarks>Provided image has to be in RGB</remarks>
		internal Inspection(Bitmap image, Config config)
		{
			_config = config;
			_image = image;
		}

		/// <summary>
		/// Constructor for inspection view processing object
		/// </summary>
		/// <param name="image">Image of the inspection view which will be processed</param>
		/// <param name="config">The config to use for this instance</param>
		/// <param name="markerPosition">Position of the marker in the given image</param>
		/// <param name="markerConfidence">Confidence of the marker in the given image</param>
		/// <remarks>Provided image has to be in RGB</remarks>
		internal Inspection(Bitmap image, Config config, Vector2 markerPosition, float markerConfidence)
		{
			_config = config;
			_image = image;
			_currentState = State.SearchedMarker;
			_markerPosition = markerPosition;
			_markerConfidence = markerConfidence;
		}

		#region Processing state handling

		private enum State
		{
			Default,
			SearchedMarker,
			ScannedTitle,
		}

		private State _currentState = State.Default;

		private void SatisfyState(State targetState)
		{
			while (_currentState < targetState)
			{
				switch (_currentState + 1)
				{
					case State.Default:
						break;
					case State.SearchedMarker:
						SearchMarker();
						break;
					case State.ScannedTitle:
						ScanTitle();
						break;
					default:
						throw new Exception("Cannot satisfy unknown state.");
				}

				_currentState++;
			}
		}

		#endregion

		/// <summary>
		/// Search for markers and pick the best matching one
		/// </summary>
		private void SearchMarker()
		{
			SatisfyState(State.Default);

			var bestConfidence = double.NegativeInfinity;
			MatchMarkerOrientations(_image, ProcessingConfig, scores =>
			{
				Cv2.MinMaxLoc(scores, out _, out var confidence, out _, out var position);
				if (confidence > bestConfidence)
				{
					bestConfidence = confidence;
					MarkerConfidence = (float)confidence;
					MarkerPosition = new Vector2(position);
				}

				// Preserve an accepted match with the configured marker.
				return _markerConfidence < InspectionConfig.MarkerThreshold;
			});
		}

		internal static void MatchMarkerOrientations(Bitmap image, Config.Processing processing, Func<Mat, bool> tryOtherOrientation)
		{
			using var source = image.ToMat();
			using var graySource = source.CvtColor(ColorConversionCodes.RGB2GRAY);
			using var marker = GetScaledMarker(processing);
			using var template = marker.ToMat();
			using var grayTemplate = template.CvtColor(ColorConversionCodes.RGB2GRAY);
			using var scores = new Mat(source.Rows - template.Rows + 1, source.Cols - template.Cols + 1, MatType.CV_32FC1);

			Cv2.MatchTemplate(graySource, grayTemplate, scores, TemplateMatchModes.CCoeffNormed);
			if (!tryOtherOrientation(scores)) return;

			// The game has used both orientations of the same magnifier.
			// Reuse the full-size score matrix for the second search.
			Cv2.Flip(grayTemplate, grayTemplate, FlipMode.Y);
			Cv2.MatchTemplate(graySource, grayTemplate, scores, TemplateMatchModes.CCoeffNormed);
			tryOtherOrientation(scores);
		}

		private void ScanTitle()
		{
			if (!ContainsMarker)
			{
				// No marker? Why even bother scanning...
				Logger.LogDebug("No marker found!");
				return;
			}

			// Compute title search box dimensions
			using var scaledMarker = GetScaledMarker(ProcessingConfig);
			var position = MarkerPosition;
			position.X += (int)(scaledMarker.Width * InspectionConfig.HorizontalTitleSearchOffsetFactor);

			// Find end of the title bar
			var closeBtnCenterHeight = MarkerPosition.Y + (scaledMarker.Height / 2);
			var lowC = InspectionConfig.CloseButtonColorLowerBound;
			var upC = InspectionConfig.CloseButtonColorUpperBound;
			var closeButtonPosition = _image.FindPixelInRange(closeBtnCenterHeight, lowC, upC, position.X);

			// Construct final search box dimensions
			var scaledTitleSearchHeight = (int)(InspectionConfig.BaseTitleSearchHeight * ProcessingConfig.Scale);
			var scaledTitleSearchWidth = (int)(InspectionConfig.BaseTitleSearchWidth * ProcessingConfig.Scale);
			var height = Math.Min(scaledTitleSearchHeight, _image.Height - position.Y);
			var width = Math.Min(scaledTitleSearchWidth, _image.Width - position.X);
			if (closeButtonPosition > 0)
			{
				// Calculate width of search box to the close button edge
				var tmpWidth = closeButtonPosition - position.X;
				// Shorten the width to account for extra buttons ( for example sort buttons )
				var titleSearchRightPadding =
					(int)(InspectionConfig.BaseTitleSearchRightPadding * ProcessingConfig.Scale);
				tmpWidth -= titleSearchRightPadding;
				// Apply new width if its the new minimum width
				width = Math.Min(width, tmpWidth);
			}

			// The marker offset or close-button padding can leave no visible title to crop.
			if (width <= 0 || height <= 0)
			{
				Logger.LogDebug("Title search box has non-positive dimensions; skipping title scan.");
				return;
			}

			// Crop image to title search box
			var searchBox = _image.Crop(position.X, position.Y, width, height);

			// Rescale title search box to 4k, adjusting the font size to the training data
			// We multiply the inverse scale with 2f to rescale to 4k instead of 1080p
			var rescaledSearchBox = searchBox.Rescale(ProcessingConfig.InverseScale * 2f);

			Title = OCR(rescaledSearchBox);
		}

		/// <summary>
		/// Perform optical character recognition on a image
		/// </summary>
		/// <param name="image">Image to perform OCR on</param>
		/// <returns>Detected characters in image</returns>
		private string OCR(Bitmap image)
		{
			// Setup tesseract
			using var mat = image.ToMat();

			// Gray scale image
			Logger.LogDebug("Gray scaling...");
			var cvu83 = mat.CvtColor(ColorConversionCodes.BGR2GRAY, 1);

			// Binarize image
			Logger.LogDebug("Binarizing...");
			cvu83 = cvu83.Threshold(120, 255, ThresholdTypes.BinaryInv);

			// Convert to Pix
			using var pix = PixConverter.ToPix(cvu83.ToBitmap());

			// OCR
			Logger.LogDebug("Applying OCR...");
			using var result = GetTesseractEngine().Process(pix);
			var text = result.GetText();

			Logger.LogDebug("Read: " + text);
			return text.CyrillicToLatin().Trim();
		}

		/// <summary>
		/// Creates an instance of the OCRTesseract class. Initializes Tesseract.
		/// </summary>
		/// <returns>Tesseract instance trained for the bender font</returns>
		private TesseractEngine GetTesseractEngine()
		{
			// Return if tesseract instance was already created
			var tesseractEngine = InspectionConfig.TesseractEngine;
			if (tesseractEngine != null) return tesseractEngine;

			// Check if trained data is present
			var langCode = _config.ProcessingConfig.Language.ToISO3Code();
			var traineddataPath = $"{PathConfig.TrainedData}\\{langCode}.traineddata";
			if (!File.Exists(traineddataPath))
			{
				var message = "Could not find traineddata at: " + traineddataPath;
				var ex = new ArgumentException(message, PathConfig.TrainedData);
				throw ex;
			}

			// Load additional language to expand the primary one
			var addLang = _config.ProcessingConfig.Language switch
			{
				//Language.Chinese => "eng",
				Language.Czech => "+eng",
				Language.Japanese => "+eng",
				Language.Korean => "+eng",
				Language.Russian => "+eng",
				_ => "",
			};

			var language = langCode + addLang;

			// Create a tesseract instance
			InspectionConfig.TesseractEngine = new TesseractEngine(PathConfig.TrainedData, language, EngineMode.LstmOnly);
			InspectionConfig.TesseractEngine.DefaultPageSegMode = PageSegMode.RawLine;

			return InspectionConfig.TesseractEngine;
		}

		/// <summary>
		/// Generate a marker bitmap
		/// </summary>
		/// <remarks><see cref="Config.Processing.Scale"/> is already accounted for.</remarks>
		/// <returns>A rescaled and alpha blended version of <see cref="Config.Processing.Inspection.Marker"/></returns>
		private static Bitmap GetScaledMarker(Config.Processing processing)
		{
			var settings = processing.InspectionConfig;
			var scaled = settings.Marker.Rescale(settings.MarkerItemScale * processing.Scale);
			try
			{
				return scaled.TransparentToColor(settings.MarkerBackgroundColor);
			}
			finally
			{
				if (!ReferenceEquals(scaled, settings.Marker))
					scaled.Dispose();
			}
		}

		/// <summary>
		/// Get the item, best matching the scanned title
		/// </summary>
		/// <returns>Item instance</returns>
		private Item GetItem()
		{
			if (_title.Length == 0) return null;

			var items = _config.RatStashDB.GetItems();
			return items.Aggregate((i1, i2) =>
			{
				var i1Dist = i1.Name.CyrillicToLatin().NormedLevenshteinDistance(Title);
				var i2Dist = i2.Name.CyrillicToLatin().NormedLevenshteinDistance(Title);
				return i1Dist > i2Dist ? i1 : i2;
			});
		}
	}
}

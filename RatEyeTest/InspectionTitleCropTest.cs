using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using RatEye;
using RatStash;
using Xunit;
using Color = System.Drawing.Color;

namespace RatEyeTest
{
	[SupportedOSPlatform("windows")]
	public class InspectionTitleCropTest
	{
		[Fact]
		public void MarkerAtRightEdgeReturnsNoItem()
		{
			AssertInvalidCropReturnsNoItem(null);
		}

		[Theory]
		[InlineData(0)]
		[InlineData(-20)]
		public void CloseButtonPaddingLeavingNoTitleReturnsNoItem(int widthAfterPadding)
		{
			AssertInvalidCropReturnsNoItem(widthAfterPadding);
		}

		private static void AssertInvalidCropReturnsNoItem(int? widthAfterPadding)
		{
			var config = new Config();
			var processing = config.ProcessingConfig;
			processing.Scale = Config.Processing.Resolution2Scale(3440, 1440);
			processing.UseCache = false;
			var settings = processing.InspectionConfig;
			var database = Database.FromItems(new[] { new Item { Name = "Rye croutons", Id = "test" } });
			var engine = new RatEyeEngine(config, database);

			using var scaledMarker = settings.Marker.Rescale(settings.MarkerItemScale * processing.Scale);
			using var marker = scaledMarker.TransparentToColor(settings.MarkerBackgroundColor);
			var height = (int)(50 * processing.Scale);
			var width = height + (int)(600 * processing.Scale);
			using var capture = new Bitmap(width, height, PixelFormat.Format24bppRgb);
			var markerX = widthAfterPadding.HasValue ? 30 : capture.Width - marker.Width;
			const int markerY = 12;
			using (var graphics = Graphics.FromImage(capture))
			{
				graphics.Clear(settings.MarkerBackgroundColor);
				graphics.DrawImageUnscaled(marker, markerX, markerY);
			}

			if (widthAfterPadding is int titleWidth)
			{
				var titleX = markerX + (int)(marker.Width * settings.HorizontalTitleSearchOffsetFactor);
				var padding = (int)(settings.BaseTitleSearchRightPadding * processing.Scale);
				capture.SetPixel(titleX + padding + titleWidth, markerY + marker.Height / 2, Color.FromArgb(64, 12, 12));
			}

			var inspection = engine.NewInspection(capture);
			Assert.True(inspection.ContainsMarker);
			Assert.Equal(markerX, inspection.MarkerPosition.X);
			Assert.Equal(markerY, inspection.MarkerPosition.Y);
			Assert.Null(inspection.Item);
			Assert.Empty(inspection.Title);
		}
	}
}

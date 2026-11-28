using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using RatEye;
using RatEye.Processing;
using RatStash;
using Xunit;

namespace RatEyeTest
{
	// Keep the synthetic OCR cases from running concurrently
	// with the existing screenshot fixtures.
	[CollectionDefinition("Synthetic inspection OCR", DisableParallelization = true)]
	public class SyntheticInspectionOcrCollection { }

	[Collection("Synthetic inspection OCR")]
	[SupportedOSPlatform("windows")]
	public class InspectionMarkerTest
	{
		private const string MirroredMarkerPath = "TestData/FHD/MirroredInspectionMarker.png";
		private static readonly Item Croutons = new Item { Id = "croutons", Name = "Rye croutons" };
		private static readonly Item Water = new Item { Id = "water", Name = "Bottle of water" };

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SingleInspectionReadsTitleWithEitherMarker(bool mirrored)
		{
			var config = NewConfig();
			using var legacyMarker = config.ProcessingConfig.InspectionConfig.Marker;
			using var mirroredMarker = new Bitmap(MirroredMarkerPath);
			var position = new Point(45, 12);
			using var image = DrawInspections(config, (mirrored ? mirroredMarker : legacyMarker, position, Croutons.Name));
			var engine = new RatEyeEngine(config, Database.FromItems(new[] { Croutons, Water }));

			AssertInspection(engine.NewInspection(image), position, Croutons);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void MultiInspectionReadsBothMarkersInScreenOrder(bool configureMirroredMarker)
		{
			var config = NewConfig();
			var settings = config.ProcessingConfig.InspectionConfig;
			using var legacyMarker = settings.Marker;
			using var mirroredMarker = new Bitmap(MirroredMarkerPath);
			if (configureMirroredMarker)
				settings.Marker = mirroredMarker;
			var top = new Point(90, 12);
			var bottom = new Point(25, 78);
			using var image = DrawInspections(config, (legacyMarker, top, Croutons.Name), (mirroredMarker, bottom, Water.Name));
			var engine = new RatEyeEngine(config, Database.FromItems(new[] { Croutons, Water }));

			Assert.Collection(engine.NewMultiInspection(image).Inspections,
				inspection => AssertInspection(inspection, top, Croutons),
				inspection => AssertInspection(inspection, bottom, Water));
		}

		[Fact]
		public void SingleInspectionKeepsAcceptedConfiguredMarker()
		{
			var config = NewConfig();
			using var legacyMarker = config.ProcessingConfig.InspectionConfig.Marker;
			using var modifiedLegacyMarker = new Bitmap(legacyMarker);
			using var mirroredMarker = new Bitmap(MirroredMarkerPath);
			for (var x = 0; x < 4; x++)
				modifiedLegacyMarker.SetPixel(x, 0, System.Drawing.Color.White);

			var position = new Point(45, 12);
			using var image = DrawInspections(config,
				(modifiedLegacyMarker, position, Croutons.Name),
				(mirroredMarker, new Point(90, 78), Water.Name));
			var engine = new RatEyeEngine(config, Database.FromItems(new[] { Croutons, Water }));

			AssertInspection(engine.NewInspection(image), position, Croutons);
		}

		[Fact]
		public void MultiInspectionReportsOneMatchWhenBothOrientationsAgree()
		{
			var config = NewConfig();
			var settings = config.ProcessingConfig.InspectionConfig;
			using var legacyMarker = settings.Marker;
			using var symmetricMarker = new Bitmap(21, 21, PixelFormat.Format24bppRgb);
			for (var y = 0; y < symmetricMarker.Height; y++)
			{
				for (var x = 0; x <= symmetricMarker.Width / 2; x++)
				{
					var value = (x * x + y * y * y) % 11 < 5 ? System.Drawing.Color.White : settings.MarkerBackgroundColor;
					symmetricMarker.SetPixel(x, y, value);
					symmetricMarker.SetPixel(symmetricMarker.Width - x - 1, y, value);
				}
			}

			settings.Marker = symmetricMarker;
			var position = new Point(45, 12);
			using var image = DrawInspections(config, (symmetricMarker, position, Croutons.Name));
			var engine = new RatEyeEngine(config, Database.FromItems(new[] { Croutons, Water }));

			AssertInspection(Assert.Single(engine.NewMultiInspection(image).Inspections), position, Croutons);
		}

		private static Config NewConfig() => new Config
		{
			PathConfig = new Config.Path { TrainedData = "Data/traineddata/fast" },
			ProcessingConfig = new Config.Processing
			{
				Scale = Config.Processing.Resolution2Scale(3440, 1440),
				UseCache = false,
			},
		};

		private static Bitmap DrawInspections(Config config, params (Bitmap Marker, Point Position, string Title)[] windows)
		{
			var settings = config.ProcessingConfig.InspectionConfig;
			var markerScale = config.ProcessingConfig.Scale * settings.MarkerItemScale;
			var image = new Bitmap(600, 125, PixelFormat.Format24bppRgb);
			using var graphics = Graphics.FromImage(image);
			using var font = new Font("Arial", 13, FontStyle.Regular, GraphicsUnit.Pixel);
			graphics.Clear(settings.MarkerBackgroundColor);
			foreach (var (marker, position, title) in windows)
			{
				using var scaled = marker.Rescale(markerScale);
				using var composited = scaled.TransparentToColor(settings.MarkerBackgroundColor);
				graphics.DrawImageUnscaled(composited, position);
				var titleX = position.X + (int)(composited.Width * settings.HorizontalTitleSearchOffsetFactor);
				graphics.DrawString(title, font, Brushes.White, titleX + 3, position.Y + 1);
			}
			return image;
		}

		private static void AssertInspection(Inspection inspection, Point position, Item item)
		{
			Assert.True(inspection.ContainsMarker);
			Assert.Equal(position, (Point)inspection.MarkerPosition);
			Assert.Equal(item.Name, inspection.Title);
			Assert.Equal(item.Id, inspection.Item?.Id);
		}
	}
}

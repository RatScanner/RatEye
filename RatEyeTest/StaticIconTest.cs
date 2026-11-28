using System.Drawing;
using System.IO;
using System.Linq;
using OpenCvSharp;
using OpenCvSharp.Extensions;
using RatEye;
using Xunit;
using Icon = RatEye.Processing.Icon;

namespace RatEyeTest
{
	public class StaticIconTest : TestEnvironment
	{
		[Fact]
		public void ItemFHD()
		{
			var image = new Bitmap("TestData/FHD/Inventory2.png");
			var inventory = GetRatEyeEngine().NewInventory(image);
			var icon = inventory.LocateIcon(new Vector2(735, 310));
			Assert.Equal("Peltor ComTac 2 headset", icon.Item.Name);
			Assert.Equal("5645bcc04bdc2d363b8b4572", icon.Item.Id);
			var expectedPath = Path.GetFullPath("Data/Icons/5645bcc04bdc2d363b8b4572.png");
			Assert.Equal(expectedPath, Path.GetFullPath(icon.IconPath));
			Assert.False(icon.Rotated);
		}

		//[Fact]
		//public void ItemFHDOCR()
		//{
		//	var image = new Bitmap("TestData/FHD/Inventory2.png");
		//	var engine = GetRatEyeEngine();
		//	engine.Config.ProcessingConfig.IconConfig.ScanMode = Config.Processing.Icon.ScanModes.OCR;

		//	var inventory = engine.NewInventory(image);
		//	var icon = inventory.LocateIcon(new Vector2(735, 310));
		//	Assert.Equal("Peltor ComTac 2 headset", icon.Item.Name);
		//	Assert.Equal("5645bcc04bdc2d363b8b4572", icon.Item.Id);
		//	var expectedPath = Path.GetFullPath("Data/Icons/5645bcc04bdc2d363b8b4572.png");
		//	Assert.Equal(expectedPath, Path.GetFullPath(icon.IconPath));
		//	Assert.False(icon.Rotated);
		//}

		[Fact]
		public void ItemFHDRotated()
		{
			var image = new Bitmap("TestData/FHD/Inventory2.png");
			var inventory = GetRatEyeEngine().NewInventory(image);
			var icon = inventory.LocateIcon(new Vector2(1080, 580));
			Assert.Equal("5448fee04bdc2dbc018b4567", icon.Item.Id);
			var expectedPath = Path.GetFullPath("Data/Icons/5448fee04bdc2dbc018b4567.png");
			Assert.Equal(expectedPath, Path.GetFullPath(icon.IconPath));
			Assert.True(icon.Rotated);
			Assert.Equal(new Vector2(7, 6), icon.ItemPosition);
		}

		[Fact]
		public void ItemQHD()
		{
			var scale = Config.Processing.Resolution2Scale(2560, 1440);
			var ratEye = GetRatEyeEngine(scale);

			var image = new Bitmap("TestData/QHD/Container.png");
			var inventory = ratEye.NewInventory(image);
			var icon = inventory.LocateIcon(new Vector2(640, 840));
			Assert.Equal(new Vector2(9, 8), icon.ItemPosition);
			Assert.Equal("Wrench", icon.Item.Name);
			Assert.Equal("590c311186f77424d1667482", icon.Item.Id);
			var expectedPath = Path.GetFullPath("Data/Icons/590c311186f77424d1667482.png");
			Assert.Equal(expectedPath, Path.GetFullPath(icon.IconPath));
			Assert.False(icon.Rotated);
		}

		[Theory]
		[InlineData(85, 87, false)]
		[InlineData(85, 85, false)]
		[InlineData(169, 87, true)]
		public void ItemQHDWhenRescaledCaptureIsOnePixelShort(int width, int height, bool rotated)
		{
			var id = rotated ? "5448fee04bdc2dbc018b4567" : "590c311186f77424d1667482";
			var engine = GetRatEyeEngine(Config.Processing.Resolution2Scale(2560, 1440),
				GetItemDatabase().Filter(item => item.Id == id));
			var slotSize = rotated ? new Vector2(1, 2) : Vector2.One;
			using var template = engine.Config.IconManager.StaticIcons[slotSize].Values.Single().Clone();
			if (rotated)
				Cv2.Rotate(template, template, RotateFlags.Rotate90Clockwise);

			using var rendered = template.Resize(new OpenCvSharp.Size(width, height), interpolation: InterpolationFlags.Linear);
			using var capture = rendered.ToBitmap();
			var icon = new Icon(capture, Vector2.Zero, new Vector2(width, height), engine.Config);

			Assert.Equal(id, icon.Item?.Id);
			Assert.InRange(icon.DetectionConfidence, 0.9f, 1f);
			Assert.Equal(rotated, icon.Rotated);
			Assert.Equal(Vector2.Zero, icon.ItemPosition);
		}

		[Fact]
		public void ItemQHDWhenCaptureIsClippedPastRoundingMarginReturnsNoMatch()
		{
			var engine = GetRatEyeEngine(Config.Processing.Resolution2Scale(2560, 1440),
				GetItemDatabase().Filter(item => item.Id == "590c311186f77424d1667482"));
			// A highlighted box can be clipped at the image edge after its slot size has been determined.
			using var capture = new Bitmap(80, 87, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
			var icon = new Icon(capture, Vector2.Zero, new Vector2(85, 87), engine.Config);

			Assert.Null(icon.Item);
			Assert.Equal(0f, icon.DetectionConfidence);
		}

		//[Fact]
		//public void ItemQHDOCR()
		//{
		//	var image = new Bitmap("TestData/QHD/Container.png");
		//	var scale = Config.Processing.Resolution2Scale(2560, 1440);
		//	var engine = GetRatEyeEngine(scale);
		//	engine.Config.ProcessingConfig.IconConfig.ScanMode = Config.Processing.Icon.ScanModes.OCR;

		//	var inventory = engine.NewInventory(image);
		//	var icon = inventory.LocateIcon(new Vector2(735, 330));
		//	Assert.Equal("Bolts", icon.Item.Name);
		//	Assert.Equal("57347c5b245977448d35f6e1", icon.Item.Id);
		//	Assert.False(icon.Rotated);
		//}

		[Fact]
		public void GridTest()
		{
			var scale = Config.Processing.Resolution2Scale(1920, 1080);
			var ratEye = GetRatEyeEngine(scale);

			var image = new Bitmap("TestData/FHD/InventoryHighlighted3H.png");
			var inventory = ratEye.NewInventory(image);
			var icon = inventory.LocateIcon();
			Assert.NotNull(icon.Item);
		}

		[Fact]
		public void FilteredDatabaseTest()
		{
			var itemDatabase = GetItemDatabase();
			itemDatabase = itemDatabase.Filter(item => item.Id != "5645bcc04bdc2d363b8b4572");

			var scale = Config.Processing.Resolution2Scale(1920, 1080);
			var ratEye = GetRatEyeEngine(scale, itemDatabase);

			var image = new Bitmap("TestData/FHD/Inventory2.png");
			var inventory = ratEye.NewInventory(image);
			var icon = inventory.LocateIcon(new Vector2(735, 310));
			Assert.NotEqual("5645bcc04bdc2d363b8b4572", icon.Item.Id);
		}

		private RatEyeEngine GetRatEyeEngine(float scale = 1f, RatStash.Database itemDatabase = null)
		{
			var config = new Config()
			{
				PathConfig = new Config.Path()
				{
					StaticIcons = "Data/Icons",
					TrainedData = "Data/traineddata/best",
				},
				ProcessingConfig = new Config.Processing()
				{
					Scale = scale,
					IconConfig = new Config.Processing.Icon()
					{
						UseStaticIcons = true,
					},
				},
			};
			return new RatEyeEngine(config, itemDatabase ?? GetItemDatabase());
		}
	}
}

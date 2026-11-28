using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Point = OpenCvSharp.Point;

namespace RatEye.Processing
{
	/// <summary>
	/// Represents multiple <see cref="RatEye.Processing.Inspection"/>
	/// </summary>
	public class MultiInspection
	{
		private readonly Config _config;
		private readonly Bitmap _image;

		private Config.Path PathConfig => _config.PathConfig;
		private Config.Processing ProcessingConfig => _config.ProcessingConfig;
		private Config.Processing.Inspection InspectionConfig => ProcessingConfig.InspectionConfig;

		// Backing property fields
		private List<Inspection> _inspections;

		/// <summary>
		/// List of all inspections found in the image
		/// </summary>
		public List<Inspection> Inspections
		{
			get
			{
				SatisfyState(State.SearchedMarkers);
				return _inspections;
			}
			private set => _inspections = value;
		}

		/// <summary>
		/// Constructor for MultiInspection view processing object
		/// </summary>
		/// <param name="image">Image of the multiInspection view which will be processed</param>
		/// <param name="config">The config to use for this instance></param>
		/// <remarks>Provided image has to be in RGB</remarks>
		internal MultiInspection(Bitmap image, Config config)
		{
			_config = config;
			_image = image;
		}

		#region Processing state handling

		private enum State
		{
			Default,
			SearchedMarkers,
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
					case State.SearchedMarkers:
						SearchMarker();
						break;
					default:
						throw new Exception("Cannot satisfy unknown state.");
				}

				_currentState++;
			}
		}

		#endregion

		/// <summary>
		/// Search for all different marker types and pick the best matching one
		/// </summary>
		private void SearchMarker()
		{
			SatisfyState(State.Default);

			var threshold = InspectionConfig.MarkerThreshold;
			var positions = new HashSet<Point>();
			Inspection.MatchMarkerOrientations(_image, ProcessingConfig, scores =>
			{
				Cv2.Threshold(scores, scores, threshold, 1, ThresholdTypes.Binary);
				using var nonZeroes = scores.FindNonZero();
				if (!nonZeroes.Empty())
				{
					nonZeroes.GetArray(out Point[] points);
					positions.UnionWith(points);
				}

				return true;
			});

			_inspections = positions
				.OrderBy(point => point.Y)
				.ThenBy(point => point.X)
				.Select(point => new Inspection(_image, _config, new Vector2(point), threshold))
				.ToList();
		}
	}
}

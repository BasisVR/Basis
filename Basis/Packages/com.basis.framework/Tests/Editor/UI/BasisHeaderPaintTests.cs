using System;
using Basis.BasisUI;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.UI
{
    /// <summary>The styles of the line beside the settings title: readable at every moment, slow enough, and free of garbage.</summary>
    [TestFixture]
    public class BasisHeaderPaintTests
    {
        private const float Frame = 1f / 30f;

        private static readonly Color Letter = new Color(0.98f, 0.984f, 0.992f);

        private static BasisHeaderPaint Paint(BasisReadoutStyle style)
        {
            BasisHeaderPaint paint = new BasisHeaderPaint();
            paint.Set(style, Letter);
            return paint;
        }

        private static float Light(Color color)
        {
            Color linear = color.linear;
            return linear.r * 0.2126f + linear.g * 0.7152f + linear.b * 0.0722f;
        }

        [Test]
        public void EveryStyleIsReadableAtEveryMoment([Values] BasisReadoutStyle style)
        {
            BasisHeaderPaint paint = Paint(style);
            Assert.That(Light(paint.Letter), Is.GreaterThan(BasisHeaderPaint.LeastLight - 0.01f));
            for (float time = 0f; time < 20f; time += Frame)
            {
                for (int letter = 0; letter < 40; letter++)
                {
                    Assert.That(Light(paint.ColorOf(letter, time, time % 1f)), Is.GreaterThan(BasisHeaderPaint.LeastLight - 0.01f));
                }
            }
        }

        [Test]
        public void NoLetterGetsBrighterMoreThanTwiceASecond([Values] BasisReadoutStyle style)
        {
            BasisHeaderPaint paint = Paint(style);
            for (int letter = 0; letter < 40; letter++)
            {
                int rises = 0;
                float low = float.MaxValue;
                bool rising = false;
                // Ten seconds at the highest speed.
                for (float time = 0f; time < 10f; time += Frame)
                {
                    float light = Light(paint.ColorOf(letter, time * 2f, time % 1f));
                    if (!rising && light > low + 0.1f)
                    {
                        rising = true;
                        rises++;
                    }
                    if (light < low || (rising && light < low + 0.05f))
                    {
                        low = light;
                        rising = false;
                    }
                }
                Assert.That(rises, Is.LessThanOrEqualTo(20));
            }
        }

        [Test]
        public void TheWaveStaysNearTheLine()
        {
            BasisHeaderPaint paint = Paint(BasisReadoutStyle.Wave);
            for (int letter = 0; letter < 200; letter++)
            {
                Assert.That(Mathf.Abs(paint.LiftOf(letter, letter * 0.13f)), Is.LessThanOrEqualTo(2.51f));
            }
            Assert.That(Paint(BasisReadoutStyle.Rainbow).LiftOf(3, 1f), Is.Zero);
        }

        [Test]
        public void PaintingAllocatesNothing()
        {
            foreach (BasisReadoutStyle style in Enum.GetValues(typeof(BasisReadoutStyle)))
            {
                BasisHeaderPaint paint = Paint(style);
                paint.ColorOf(0, 0f, 0f);
                paint.LiftOf(0, 0f);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int letter = 0; letter < 1000; letter++)
                {
                    paint.ColorOf(letter, 1f, 0.5f);
                    paint.LiftOf(letter, 1f);
                }
                Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
            }
        }

        [Test]
        public void EveryStyleHasItsSavedName()
        {
            Assert.That(BasisReadoutWindow.Styles.Length, Is.EqualTo(Enum.GetValues(typeof(BasisReadoutStyle)).Length));
        }

        [Test]
        public void AGradeOnTheEdgeDoesNotFlicker()
        {
            BasisReadingGrades grades = default;
            BasisReadings readings = default;
            int changes = 0;
            for (int Index = 0; Index < 100; Index++)
            {
                readings.FrameRate = Index % 2 == 0 ? 81.1f : 80.9f;
                changes += grades.Update(readings, 90f, Index * 0.1f) ? 1 : 0;
            }
            Assert.That(changes, Is.LessThanOrEqualTo(11));
            readings.FrameRate = 20f;
            grades.Update(readings, 90f, 100f);
            Assert.That(grades.Of(BasisReadout.FrameRate), Is.EqualTo(BasisReadingGrade.Poor));
        }

        [Test]
        public void TheMinuteKnowsItsSlowestAndFastestSecond()
        {
            BasisRateMinute minute = new BasisRateMinute();
            void Run(int rate, int seconds)
            {
                for (int Index = 0; Index < rate * seconds; Index++)
                {
                    minute.AddFrame(1f / rate);
                }
            }
            minute.AddFrame(0.01f);
            Assert.That(minute.Lowest, Is.Zero);
            Run(32, 5);
            Run(64, 5);
            Assert.That(minute.Lowest, Is.EqualTo(32f).Within(1f));
            Assert.That(minute.Highest, Is.EqualTo(64f).Within(1f));
            Run(64, 62);
            Assert.That(minute.Lowest, Is.EqualTo(64f).Within(1f));
        }
    }
}

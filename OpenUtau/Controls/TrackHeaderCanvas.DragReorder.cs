using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using OpenUtau.App.ViewModels;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;

namespace OpenUtau.App.Controls {
    partial class TrackHeaderCanvas {
        const double DragThreshold = 4;

        UTrack? dragTrack;
        TrackHeader? dragHeader;
        double dragStartY;
        double dragGrabOffsetY;
        double dragHeaderBaseTop;
        int dragInsertIndex = -1;
        bool dragActive;
        bool suppressCaptureLostCancel;
        Border? insertIndicator;
        // LEO: auto-scroll while dragging near the top/bottom edge, and Esc to cancel.
        const double EdgeZone = 28;
        DispatcherTimer? autoScrollTimer;
        double lastDragY;
        IPointer? dragPointer;
        TopLevel? dragTopLevel;

        /// <summary>
        /// LEO: starts a reorder from anywhere on the header, once the mouse has already moved
        /// past the drag threshold (so plain clicks and the avatar tile's tap still work).
        /// </summary>
        public void BeginTrackReorderFromHeader(UTrack track, TrackHeader header, double startY, double grabOffsetY, PointerEventArgs e) {
            if (dragActive || dragTrack != null || !trackHeaders.TryGetValue(track, out var existing) || existing != header) {
                return;
            }
            dragTrack = track;
            dragHeader = header;
            dragStartY = startY;
            dragGrabOffsetY = grabOffsetY;
            dragHeaderBaseTop = Canvas.GetTop(header);
            dragInsertIndex = track.TrackNo;
            dragActive = false;
            e.Pointer.Capture(this);
            UpdateTrackReorder(header, e);
        }

        public void BeginTrackReorder(UTrack track, TrackHeader header, PointerPressedEventArgs e) {
            if (dragActive || track == null || !trackHeaders.TryGetValue(track, out var existing) || existing != header) {
                return;
            }
            dragTrack = track;
            dragHeader = header;
            dragPointer = e.Pointer;
            dragStartY = e.GetPosition(this).Y;
            dragGrabOffsetY = e.GetPosition(header).Y;
            dragHeaderBaseTop = Canvas.GetTop(header);
            dragInsertIndex = track.TrackNo;
            dragActive = false;
            e.Pointer.Capture(this);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e) {
            base.OnPointerMoved(e);
            if (dragHeader != null) {
                UpdateTrackReorder(dragHeader, e);
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e) {
            base.OnPointerReleased(e);
            if (dragHeader != null) {
                EndTrackReorder(dragHeader, e);
            }
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) {
            base.OnPointerCaptureLost(e);
            if (!suppressCaptureLostCancel && dragHeader != null) {
                FinishTrackReorder(commit: false);
            }
        }

        public void UpdateTrackReorder(TrackHeader header, PointerEventArgs e) {
            if (dragTrack == null || dragHeader != header) {
                return;
            }
            var point = e.GetPosition(this);
            if (!dragActive) {
                if (Math.Abs(point.Y - dragStartY) < DragThreshold) {
                    return;
                }
                dragActive = true;
                dragPointer = e.Pointer;
                dragHeader.Opacity = 0.85;
                dragHeader.ZIndex = 100;
                EnsureInsertIndicator();
                StartDragExtras();
            }
            lastDragY = point.Y;
            PlaceDraggedHeader();
            e.Handled = true;
        }

        void PlaceDraggedHeader() {
            if (dragHeader == null) {
                return;
            }
            Canvas.SetTop(dragHeader, lastDragY - dragGrabOffsetY);
            dragInsertIndex = GetInsertIndex(lastDragY);
            UpdateInsertIndicator();
        }

        void StartDragExtras() {
            autoScrollTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Normal, (_, _) => AutoScrollTick());
            autoScrollTimer.Start();
            dragTopLevel = TopLevel.GetTopLevel(this);
            if (dragTopLevel != null) {
                dragTopLevel.KeyDown += OnDragKeyDown;
            }
        }

        void StopDragExtras() {
            autoScrollTimer?.Stop();
            if (dragTopLevel != null) {
                dragTopLevel.KeyDown -= OnDragKeyDown;
                dragTopLevel = null;
            }
        }

        void OnDragKeyDown(object? sender, KeyEventArgs e) {
            if (e.Key != Key.Escape || dragHeader == null) {
                return;
            }
            e.Handled = true;
            var pointer = dragPointer;
            suppressCaptureLostCancel = true;
            FinishTrackReorder(commit: false);
            pointer?.Capture(null);
            suppressCaptureLostCancel = false;
        }

        void AutoScrollTick() {
            if (!dragActive || dragHeader == null || DataContext is not TracksViewModel vm || Bounds.Height <= 0) {
                return;
            }
            double delta = 0;
            if (lastDragY < EdgeZone) {
                delta = -(EdgeZone - Math.Max(lastDragY, 0)) / EdgeZone;
            } else if (lastDragY > Bounds.Height - EdgeZone) {
                delta = (lastDragY - (Bounds.Height - EdgeZone)) / EdgeZone;
            }
            if (delta == 0) {
                return;
            }
            double next = Math.Clamp(vm.TrackOffset + Math.Clamp(delta, -1, 1) * 0.25, 0, vm.VScrollBarMax);
            if (next != vm.TrackOffset) {
                vm.TrackOffset = next;
                PlaceDraggedHeader();
            }
        }

        public void EndTrackReorder(TrackHeader header, PointerReleasedEventArgs e) {
            if (dragTrack == null || dragHeader != header) {
                return;
            }
            suppressCaptureLostCancel = true;
            FinishTrackReorder(commit: true);
            suppressCaptureLostCancel = false;
            e.Handled = true;
        }

        void FinishTrackReorder(bool commit) {
            StopDragExtras();
            if (dragHeader != null) {
                dragHeader.Opacity = 1;
                dragHeader.ZIndex = dragHeader.ViewModel?.IsSelected == true ? 5 : 0;
                // The list may have scrolled while dragging, so put it back where its row is now.
                dragHeader.RefreshPosition();
            }
            RemoveInsertIndicator();

            if (commit && dragActive && dragTrack != null) {
                int oldIndex = dragTrack.TrackNo;
                int targetIndex = dragInsertIndex;
                if (targetIndex > oldIndex) {
                    targetIndex--;
                }
                if (targetIndex != oldIndex && targetIndex >= 0 && targetIndex < _items.Count) {
                    DocManager.Inst.StartUndoGroup("command.track.order");
                    DocManager.Inst.ExecuteCmd(new ReorderTrackCommand(DocManager.Inst.Project, dragTrack, targetIndex));
                    DocManager.Inst.EndUndoGroup();
                }
            }

            dragTrack = null;
            dragHeader = null;
            dragPointer = null;
            dragActive = false;
            dragInsertIndex = -1;
        }

        int GetInsertIndex(double y) {
            if (TrackHeight <= 0 || _items.Count == 0) {
                return 0;
            }
            double relativeY = y + TrackOffset * TrackHeight;
            int index = (int)Math.Floor(relativeY / TrackHeight);
            return Math.Clamp(index, 0, _items.Count);
        }

        void EnsureInsertIndicator() {
            if (insertIndicator != null) {
                return;
            }
            insertIndicator = new Border {
                Height = 2,
                Background = Brushes.White,
                Opacity = 0.75,
                IsHitTestVisible = false,
            };
            Children.Add(insertIndicator);
        }

        void UpdateInsertIndicator() {
            if (insertIndicator == null || TrackHeight <= 0) {
                return;
            }
            double top = dragInsertIndex * TrackHeight - TrackOffset * TrackHeight - 1;
            Canvas.SetTop(insertIndicator, top);
            insertIndicator.Width = Bounds.Width > 0 ? Bounds.Width : 300;
            Canvas.SetLeft(insertIndicator, 0);
        }

        void RemoveInsertIndicator() {
            if (insertIndicator == null) {
                return;
            }
            Children.Remove(insertIndicator);
            insertIndicator = null;
        }
    }
}

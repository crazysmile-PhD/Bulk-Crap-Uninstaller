/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.ComponentModel;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using Klocman.Extensions;
using Klocman.Tools;

namespace Klocman.Forms
{
    public sealed partial class LoadingDialog : Form
    {
        private readonly Thread _workThread;
        private readonly LoadingDialogInterface _controller;
        private Point _offset;
        private ContentAlignment _ownerAlignment;
        private bool _startAutomatically;
        private bool _waitForWorkOnCancel;
        private bool _workFinished;

        internal LoadingDialog(string title, Action<LoadingDialogInterface> action)
        {
            InitializeComponent();

            Text = title;
            label1.Text = title;

            UseWaitCursor = true;

            _controller = new LoadingDialogInterface(this);

            _workThread = new Thread(() =>
            {
                try
                {
                    _controller.WaitTillDialogIsReady();
                    action(_controller);
                }
                catch (Exception ex)
                {
                    Error = ex;
                }

                if (!_waitForWorkOnCancel)
                {
                    _controller.CloseDialog();
                    return;
                }

                // A close request can arrive after the worker's last Abort check.
                // Publish completion and close in one UI callback so that request still counts.
                this.SafeInvoke(() =>
                {
                    if (_controller.Abort) Error ??= new OperationCanceledException();
                    _workFinished = true;
                    _controller.CloseDialog();
                });
            })
            { Name = "LoadingDialogThread - " + title };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                const int csDropshadow = 0x20000;
                var cp = base.CreateParams;
                cp.ClassStyle |= csDropshadow;
                return cp;
            }
        }

        public static Form DefaultOwner { get; set; }

        public Exception Error { get; private set; }

        internal ProgressBar ProgressBar => progressBar;
        internal ProgressBar SubProgressBar => progressBar2;













        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        internal bool SubProgressVisible
        {
            get { return progressBar2.Visible; }
            set
            {
                progressBar2.Visible = value;
                label2.Visible = value;
            }
        }

        internal Label StatusLabel => label1;
        internal Label SubStatusLabel => label2;


        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            if (Owner?.Icon != null)
                Icon = Owner.Icon;
            else
            {
                try
                {
                    Icon = ProcessTools.GetIconFromEntryExe();
                }
                catch
                {

                }
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            if (Owner != null)
            {
                Owner.Move += OwnerOnMove;
                Owner.Resize += OwnerOnMove;

                OwnerOnMove(this, e);
            }

            if (_startAutomatically)
                StartWork();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (Owner != null)
            {
                Owner.Move -= OwnerOnMove;
                Owner.Resize -= OwnerOnMove;
            }

            base.OnClosing(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_waitForWorkOnCancel && !_workFinished && e.CloseReason == CloseReason.UserClosing)
            {
                _controller.Abort = true;
                e.Cancel = true;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _controller.Abort = true;
            base.OnFormClosed(e);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);

            OwnerOnMove(this, e);
        }

        private void OwnerOnMove(object sender, EventArgs eventArgs)
        {
            if (Owner == null) return;

            var newPos = new Point();

            switch (_ownerAlignment)
            {
                case ContentAlignment.MiddleLeft:
                case ContentAlignment.MiddleCenter:
                case ContentAlignment.MiddleRight:
                    newPos.Y = Owner.Location.Y + Owner.Size.Height / 2 - Size.Height / 2;
                    break;

                case ContentAlignment.BottomLeft:
                case ContentAlignment.BottomCenter:
                case ContentAlignment.BottomRight:
                    newPos.Y = Owner.Location.Y + Owner.Size.Height - Size.Height;
                    break;

                default:
                    break;
            }
            switch (_ownerAlignment)
            {
                case ContentAlignment.TopCenter:
                case ContentAlignment.MiddleCenter:
                case ContentAlignment.BottomCenter:
                    newPos.X = Owner.Location.X + Owner.Size.Width / 2 - Size.Width / 2;
                    break;
                case ContentAlignment.TopRight:
                case ContentAlignment.MiddleRight:
                case ContentAlignment.BottomRight:
                    newPos.X = Owner.Location.X + Owner.Size.Width - Size.Width;
                    break;

                default:
                    break;
            }

            newPos.X += _offset.X;
            newPos.Y += _offset.Y;
            Location = newPos;
        }









        public static LoadingDialog Show(Form owner, string title, Action<LoadingDialogInterface> action,
            Point offset = default(Point), ContentAlignment ownerAlignment = ContentAlignment.MiddleCenter)
        {
            if (owner == null) owner = DefaultOwner;

            while (owner != null && owner.OwnedForms.Length > 0) owner = owner.OwnedForms[0];

            var loadBar = new LoadingDialog(title, action)
            {
                _offset = offset,
                _ownerAlignment = ownerAlignment,
                Owner = owner,
                StartPosition = FormStartPosition.Manual,
                _startAutomatically = false,
            };

            if (loadBar.Owner != null && (loadBar.Owner.IsDisposed || !loadBar.Owner.IsHandleCreated))
            {

                loadBar.Owner = null;
            }

            loadBar.Show(loadBar.Owner);
            return loadBar;
        }









        public static Exception ShowDialog(Form owner, string title, Action<LoadingDialogInterface> action,
            Point offset = default(Point), ContentAlignment ownerAlignment = ContentAlignment.MiddleCenter,
            bool waitForWorkOnCancel = false)
        {
            using (var loadBar = new LoadingDialog(title, action)
            {
                _offset = offset,
                _ownerAlignment = ownerAlignment,
                Owner = owner ?? DefaultOwner,
                StartPosition = FormStartPosition.Manual,
                _startAutomatically = true,
                _waitForWorkOnCancel = waitForWorkOnCancel
            })
            {
                if (loadBar.Owner != null && (loadBar.Owner.IsDisposed || !loadBar.Owner.IsHandleCreated))
                {

                    loadBar.Owner = null;
                }

                loadBar.ShowDialog(loadBar.Owner);
                return loadBar.Error;
            }
        }

        public void StartWork(bool waitForWorkOnCancel)
        {
            _waitForWorkOnCancel = waitForWorkOnCancel;
            StartWork();
        }

        public void StartWork()
        {
            _workThread.Start();
        }

        private void panel1_Resize(object sender, EventArgs e)
        {
            Size = panel1.Size;
        }
    }
}
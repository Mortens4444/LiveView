using Mtf.Extensions.Interfaces;
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace LiveView.Services
{
    /// <summary>
    /// Keeps what the user sees of a tree (collapsed nodes, selected node, scroll position) while its nodes are replaced by new ones.
    /// The new nodes are found by the Id of the model in their Tag, or by their Name when the Tag is not a model.
    /// </summary>
    public class TreeViewState
    {
        private readonly TreeView treeView;
        private readonly HashSet<string> collapsedNodes = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> visibleNodes = new List<string>();
        private readonly string selectedNode;
        private readonly string rootOfSelectedNode;

        private TreeViewState(TreeView treeView)
        {
            this.treeView = treeView;

            foreach (var node in GetNodes(treeView.Nodes))
            {
                // A node without children is not collapsed: it has to be open when it gets its first child.
                if (node.Nodes.Count > 0 && !node.IsExpanded)
                {
                    collapsedNodes.Add(GetPath(node));
                }
            }

            var visibleNode = treeView.TopNode;
            for (var i = 0; i < treeView.VisibleCount && visibleNode != null; i++)
            {
                visibleNodes.Add(GetPath(visibleNode));
                visibleNode = visibleNode.NextVisibleNode;
            }

            if (treeView.SelectedNode != null)
            {
                selectedNode = GetPath(treeView.SelectedNode);
                rootOfSelectedNode = GetPath(GetRoot(treeView.SelectedNode));
            }
        }

        public static void KeepWhile(TreeView treeView, Action replaceNodes)
        {
            var state = new TreeViewState(treeView);
            Dictionary<string, TreeNode> nodes;

            treeView.BeginUpdate();
            try
            {
                replaceNodes();
                nodes = state.GetNodesByPath();
                state.ExpandNodes(nodes);
                state.SelectNode(nodes);
            }
            finally
            {
                treeView.EndUpdate();
            }

            // The tree does not know its new scroll range until EndUpdate.
            state.ScrollToTopNode(nodes);
        }

        private void ExpandNodes(Dictionary<string, TreeNode> nodes)
        {
            foreach (var node in nodes)
            {
                if (node.Value.Nodes.Count == 0 || collapsedNodes.Contains(node.Key))
                {
                    continue;
                }

                node.Value.Expand();
                if (!node.Value.IsExpanded)
                {
                    // MtfTreeView (Mtf.Controls 1.1.55) cancels the first expansion after a click on a node, even when it is done from code.
                    node.Value.Expand();
                }
            }
        }

        private void SelectNode(Dictionary<string, TreeNode> nodes)
        {
            if (selectedNode == null)
            {
                return;
            }

            // The root, not the parent, when the node has been deleted: otherwise a second click on the delete button would be about the server of the deleted camera.
            if (nodes.TryGetValue(selectedNode, out var node) || nodes.TryGetValue(rootOfSelectedNode, out node))
            {
                treeView.SelectedNode = node;
            }
        }

        private void ScrollToTopNode(Dictionary<string, TreeNode> nodes)
        {
            foreach (var visibleNode in visibleNodes)
            {
                if (nodes.TryGetValue(visibleNode, out var node))
                {
                    treeView.TopNode = node;
                    return;
                }
            }
        }

        private Dictionary<string, TreeNode> GetNodesByPath()
        {
            var result = new Dictionary<string, TreeNode>(StringComparer.Ordinal);
            foreach (var node in GetNodes(treeView.Nodes))
            {
                result.TryAdd(GetPath(node), node);
            }
            return result;
        }

        private static IEnumerable<TreeNode> GetNodes(TreeNodeCollection nodes)
        {
            foreach (TreeNode node in nodes)
            {
                yield return node;
                foreach (var child in GetNodes(node.Nodes))
                {
                    yield return child;
                }
            }
        }

        private static TreeNode GetRoot(TreeNode node)
        {
            while (node.Parent != null)
            {
                node = node.Parent;
            }
            return node;
        }

        private static string GetPath(TreeNode node)
        {
            var key = node.Tag is IHaveId<int> model ? $"{model.GetType().Name} {model.Id}" : node.Name;
            return node.Parent == null ? key : $"{GetPath(node.Parent)}\n{key}";
        }
    }
}

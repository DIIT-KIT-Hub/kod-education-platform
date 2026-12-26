import { useLingui } from "@lingui/react/macro";
import { ChevronRight, Users } from "lucide-react";
import { Link } from "react-router";
import type { UnitTreeNodeDto } from "@/shared/api/schema";
import { unitTypeIcon } from "@/shared/lib/unitTypeIcons";
import layout from "@/shared/styles/layout.module.css";
import unfold from "@/shared/styles/unfold.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Icon } from "@/shared/ui/Icon";
import styles from "./UnitTree.module.css";

/**
 * Props of {@link UnitTree}.
 */
export interface UnitTreeProps {
    /** The top-level nodes. */
    readonly nodes: readonly UnitTreeNodeDto[];
    /** Opens every branch (the tree shows search results). */
    readonly expanded: boolean;
}

/**
 * The organizational tree: organizations open, deeper branches folded until the user opens them.
 * @param props The props.
 * @returns The tree.
 */
export function UnitTree({ nodes, expanded }: UnitTreeProps) {
    return (
        <ul className={[styles.tree, layout.stagger].join(" ")}>
            {nodes.map((node) => (
                <Branch key={node.id} node={node} open expanded={expanded} />
            ))}
        </ul>
    );
}

/**
 * Props of {@link Branch}.
 */
interface BranchProps {
    /** The node. */
    readonly node: UnitTreeNodeDto;
    /** Whether the branch starts open. */
    readonly open: boolean;
    /** Opens every branch. */
    readonly expanded: boolean;
}

/**
 * A node with its children.
 * @param props The props.
 * @returns The list item.
 */
function Branch({ node, open, expanded }: BranchProps) {
    const { t } = useLingui();
    if (node.children.length === 0) {
        return (
            <li>
                <span className={styles.row}>
                    <span className={styles.spacer} />
                    <NodeLabel node={node} />
                </span>
            </li>
        );
    }

    return (
        // The name is a link, so it stands beside the folding control, never inside it: a link within a button is read
        // as one control and cannot be reached apart from it.
        <li className={styles.item}>
            <span className={styles.row}>
                <span className={styles.spacer} />
                <NodeLabel node={node} />
            </span>
            <details className={`${unfold.unfold} ${styles.branch}`} open={open || expanded}>
                <summary className={styles.toggle} aria-label={t`Підпорядковані підрозділи: ${node.name}`}>
                    <Icon icon={ChevronRight} size="sm" className={styles.chevron} />
                </summary>
                <ul>
                    {node.children.map((child) => (
                        <Branch key={child.id} node={child} open={false} expanded={expanded} />
                    ))}
                </ul>
            </details>
        </li>
    );
}

/**
 * Whether the name of a unit already says its type: «Відділ кадрів» needs no «Відділ» beside it.
 * @param node The node.
 * @returns True when the type would only repeat the name.
 */
function namesType(node: UnitTreeNodeDto): boolean {
    return node.name.toLocaleLowerCase().includes(node.type.name.toLocaleLowerCase());
}

/**
 * The icon, name, type (unless the name says it) and staff count of a node.
 * @param props The node.
 * @returns The label.
 */
function NodeLabel({ node }: { readonly node: UnitTreeNodeDto }) {
    const { t } = useLingui();
    return (
        <>
            <Icon icon={unitTypeIcon(node.type.icon)} />
            <Link className={styles.name} to={`/structure/${node.id}`}>
                {node.name}
            </Link>
            {!namesType(node) && <span className={styles.type}>{node.type.name}</span>}
            {node.staffCount > 0 && (
                <span className={styles.staff} title={t`Працівники`}>
                    <Badge icon={Users}>{node.staffCount}</Badge>
                </span>
            )}
        </>
    );
}

/**
 * Keeps the nodes whose name, abbreviation or code contains the text, with the branches that lead to them. A matching
 * node keeps all its children.
 * @param nodes The nodes.
 * @param text The search text (already lower-cased and trimmed).
 * @returns The matching part of the tree.
 */
export function filterTree(nodes: readonly UnitTreeNodeDto[], text: string): UnitTreeNodeDto[] {
    if (!text) {
        return [...nodes];
    }

    return nodes.flatMap((node) => {
        const matches = [node.name, node.shortName, node.code].some((value) => value?.toLocaleLowerCase().includes(text));
        if (matches) {
            return [node];
        }

        const children = filterTree(node.children, text);
        return children.length > 0 ? [{ ...node, children }] : [];
    });
}
